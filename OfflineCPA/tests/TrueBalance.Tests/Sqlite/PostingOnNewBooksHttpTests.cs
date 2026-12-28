using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Backend.Hosting;
using Backend.Security;
using Infrastructure.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// The real backend on a brand-new encrypted database, with no period seeded by
/// the test: a manual journal entry and an imported row both post, and the
/// book period for each date is created on first need.
/// </summary>
public sealed class PostingOnNewBooksHttpTests : SqliteStoreTestBase
{
    [Fact]
    public async Task A_manual_entry_an_imported_row_and_a_split_row_post_on_a_brand_new_database()
    {
        var args = new[]
        {
            "--contentRoot", Root,
            "--Uploads:Directory", Path.Combine(Root, "data", "user-assets"),
            "--Bookkeeping:InputDirectory", Path.Combine(Root, "data", "input"),
            "--Exports:Directory", Path.Combine(Root, "data", "exports"),
            "--ConnectionStrings:DefaultConnection=",
        };
        await using var app = BackendHost.Build(args, HostMode.Server, dataFolder: null);
        await app.StartAsync();
        var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
        client.DefaultRequestHeaders.Add(
            LocalRequestGuardMiddleware.TokenHeader, app.Services.GetRequiredService<LaunchToken>().Value);

        await PostJson(client, "/api/books/setup", new { kind = "sole-proprietor" });
        await PostJson(client, "/api/vault/setup", new { passphrase = "fake passphrase for tests" });

        var accounts = (await client.GetFromJsonAsync<JsonElement>("/api/ledger/accounts")).EnumerateArray().ToList();
        Guid First(string type) => accounts.First(a => a.GetProperty("type").GetString() == type)
            .GetProperty("accountId").GetGuid();
        var bank = First("asset");
        var income = First("revenue");
        var expense = First("expense");

        // Manual entry, sent the way the journal screen sends it: no period id.
        var draft = await PostJson(client, "/api/ledger/entries", new
        {
            date = "2026-03-05",
            memo = "Manual test entry",
            lines = new[]
            {
                new { accountId = bank, amount = 25.00m },
                new { accountId = income, amount = -25.00m },
            },
        });
        await PostJson(client, $"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post", new { });

        // Imported row, dated in a month the manual entry did not touch.
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("Date,Description,Amount\n2026-04-07,Sample Store,-12.50\n2026-05-09,Sample Store,-10.00\n"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", "statement.csv");
        var batch = (await Read(await client.PostAsync("/api/upload", content), "/api/upload"))
            .GetProperty("importBatchId").GetGuid();
        var preview = await client.GetFromJsonAsync<JsonElement>(
            $"/api/imports/{batch}/layout-preview?bankAccountId={bank}&bankName=Sample%20Bank");
        await PostJson(client, $"/api/imports/{batch}/import",
            new { bankAccountId = bank, bankName = "Sample Bank", layout = preview.GetProperty("layout") });
        var rows = await client.GetFromJsonAsync<JsonElement>($"/api/imports/{batch}/rows");
        var ids = rows.EnumerateArray().Select(r => r.GetProperty("row"))
            .OrderBy(r => r.GetProperty("date").GetString()).Select(r => r.GetProperty("id").GetGuid()).ToList();
        var rowId = ids[0];
        await PostJson(client, $"/api/imports/rows/{rowId}/post", new { categoryAccountId = expense, reviewed = true });

        // A split row, in a third month with no period yet.
        await PostJson(client, $"/api/imports/rows/{ids[1]}/post", new
        {
            categoryAccountId = expense,
            reviewed = true,
            splitLines = new[]
            {
                new { categoryAccountId = expense, amount = 6.00m },
                new { categoryAccountId = expense, amount = 4.00m },
            },
        });

        // The register lists posted lines only, so three rows here means all posted.
        var register = await client.GetFromJsonAsync<JsonElement>($"/api/ledger/accounts/{bank}/register");
        var lines = register.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(3, lines.Count);
        Assert.Equal(2.50m, lines[^1].GetProperty("balance").GetDecimal());
    }

    private static async Task<JsonElement> PostJson(HttpClient client, string route, object body)
        => await Read(await client.PostAsJsonAsync(route, body), route);

    private static async Task<JsonElement> Read(HttpResponseMessage response, string route)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{route} answered {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
