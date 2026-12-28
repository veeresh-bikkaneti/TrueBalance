using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Backend.Endpoints;
using Backend.Hosting;
using Backend.Security;
using Infrastructure.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-127: the preview route answered with a serialized Task (<c>{"result":{},"status":5,...}</c>) because
/// its lambda was <c>async</c> around a call that already returns a task, so the paper detail panel never
/// filled and the Expenses screen never got an input. These tests hold the wire shape and every mapped
/// route's return shape, and they walk a paper to the register the way the screens do.
/// </summary>
public sealed class PaperPreviewRouteTests : SqliteStoreTestBase
{
    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop 123 Main Street,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        01/10/2026,Payroll acct 111-222-333,-500.00,695.50
        """;

    private const string ExpenseReportCsv = """
        Date,Paid to,Amount,Purpose,Paid with
        01/09/2026,Fake Taxi Co,48.00,Client visit,cash
        """;

    [Fact]
    public async Task The_preview_route_answers_with_the_rows_and_not_a_serialized_task()
    {
        await using var host = await Host.OpenAsync(Root);
        var paper = await host.UploadAsync(StatementCsv, "statement.csv");

        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=12");

        // The dead shape: the wire carried the Task itself, with no rows anywhere.
        Assert.False(preview.TryGetProperty("result", out _), $"the preview answered a Task: {preview}");
        Assert.False(preview.TryGetProperty("status", out _), $"the preview answered a Task: {preview}");
        var tables = preview.GetProperty("tables");
        Assert.True(tables.GetArrayLength() > 0, $"the preview carried no table: {preview}");
        Assert.True(tables[0].GetProperty("rows").GetArrayLength() > 0, $"the preview table carried no rows: {preview}");
        var suggestions = preview.GetProperty("suggestions");
        Assert.True(suggestions.GetArrayLength() > 0, $"the preview carried no kinds: {preview}");
        Assert.Equal("statement", suggestions[0].GetProperty("kindId").GetString());
        // The rows come back masked, the same way the register shows them: no raw account or street.
        var answer = preview.ToString();
        Assert.DoesNotContain("111-222-333", answer);
        Assert.DoesNotContain("123 Main Street", answer);
    }

    [Fact]
    public async Task The_preview_answer_holds_no_unmasked_account_number()
    {
        // BG-151: the backend masker owns this rule now; the browser regex is gone. Labeled
        // suffixes (acct 4412), labeled numbers (Account #123456) and card suffixes must not
        // reach the wire raw, and a four-digit value keeps no readable digits at all.
        await using var host = await Host.OpenAsync(Root);
        const string csv = """
            Date,Description,Amount,Balance
            01/02/2026,Coffee acct 4412,-4.50,995.50
            01/05/2026,Client payment card 8821,200.00,1195.50
            01/10/2026,Payroll Account #123456,-500.00,695.50
            """;
        var paper = await host.UploadAsync(csv, "statement.csv");

        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=12");
        var answer = preview.ToString();

        Assert.DoesNotContain("acct 4412", answer);
        Assert.DoesNotContain("card 8821", answer);
        Assert.DoesNotContain("#123456", answer);
        Assert.DoesNotContain("****4412", answer); // a short value keeps no last-four either
        Assert.DoesNotContain("****8821", answer);
        Assert.Contains("[ACCT", answer); // masked tokens are what the wire carries instead
    }

    [Fact]
    public async Task Two_papers_reach_a_batch_that_posts_to_the_register_and_one_expense_splits_across_two_categories()
    {
        await using var host = await Host.OpenAsync(Root);
        var bank = await host.FirstAccountAsync("asset");
        var first = await host.AddStatementAsync(StatementCsv, "january.csv", bank);
        var second = await host.AddStatementAsync(StatementCsv.Replace("01/02/2026", "02/02/2026")
            .Replace("01/05/2026", "02/05/2026").Replace("01/10/2026", "02/10/2026"), "february.csv", bank);

        // Home's count and Sort and post read the same two lists: the paper is done, the batch is waiting.
        var papers = await host.GetAsync("/api/papers");
        Assert.DoesNotContain(papers.EnumerateArray(), p => p.GetProperty("status").GetString() == "Needs you");
        var batches = (await host.GetAsync("/api/imports")).EnumerateArray()
            .Where(b => b.GetProperty("id").GetGuid() == first || b.GetProperty("id").GetGuid() == second).ToList();
        Assert.Equal(2, batches.Count);
        // 1 is Staged: the batch is waiting on Sort and post, which is where Post all lives.
        Assert.All(batches, b => Assert.Contains(b.GetProperty("status").ToString(), new[] { "staged" }));

        // Post all posts the plain money-out lines of a batch; the register then shows each one.
        var supplies = await host.FirstAccountAsync("expense");
        foreach (var batch in batches)
        {
            var rows = (await host.GetAsync($"/api/imports/{batch.GetProperty("id").GetGuid()}/rows")).EnumerateArray().ToList();
            Assert.Equal(3, rows.Count);
            foreach (var row in rows.Where(r => r.GetProperty("row").GetProperty("amount").GetDecimal() < 0))
                await host.PostAsync($"/api/imports/rows/{row.GetProperty("row").GetProperty("id").GetGuid()}/post",
                    new { categoryAccountId = supplies, reviewed = true });
        }
        var register = await host.GetAsync($"/api/ledger/accounts/{bank}/register");
        Assert.Equal(4, register.GetProperty("rows").GetArrayLength());

        // One expense from a paper, split across two categories, posts as one balanced entry.
        var expensePaper = await host.UploadAsync(ExpenseReportCsv, "expenses.csv");
        await host.ConfirmAsync(expensePaper, "expense-report", new[]
        {
            ("date", new[] { "date" }),
            ("paidTo", new[] { "paid to", "payee" }),
            ("amount", new[] { "amount" }),
            ("purpose", new[] { "purpose", "description" }),
            ("paidWith", new[] { "paid with" }),
        });
        var added = await host.PostAsync($"/api/papers/{expensePaper}/add", new { bankAccountId = (Guid?)null });
        Assert.Equal("expenses", added.GetProperty("destination").GetString());

        var expenses = (await host.GetAsync("/api/expenses")).EnumerateArray().ToList();
        var one = Assert.Single(expenses);
        Assert.Equal(48m, one.GetProperty("amount").GetDecimal());
        var expenseId = one.GetProperty("id").GetGuid();

        // Cash, so the person names where it came out of; the split then files it under two categories.
        var splitAccounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Where(a => a.GetProperty("type").GetString() == "expense").Take(2)
            .Select(a => a.GetProperty("accountId").GetGuid()).ToList();
        Assert.Equal(2, splitAccounts.Count);
        await host.PutAsync($"/api/expenses/{expenseId}", new
        {
            categoryAccountId = splitAccounts[0],
            creditAccountId = bank,
        });
        var posted = await host.PostAsync($"/api/expenses/{expenseId}/post", new
        {
            splitLines = new[]
            {
                new { categoryAccountId = splitAccounts[0], amount = 30.00m },
                new { categoryAccountId = splitAccounts[1], amount = 18.00m },
            },
        });
        Assert.True(posted.GetProperty("posted").GetBoolean(), $"the split expense did not post: {posted}");

        var lines = (await host.GetAsync($"/api/ledger/accounts/{bank}/register")).GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(5, lines.Count);
        var expenseLine = Assert.Single(lines, l => l.GetProperty("memo").GetString()!.StartsWith("Expense:"));
        Assert.Equal(48m, expenseLine.GetProperty("credit").GetDecimal());
    }

    /// <summary>
    /// BG-127 guard: a route whose lambda wraps RunAsync in <c>async</c> answers with a serialized Task
    /// (<c>{"result":{},"status":5,...}</c>) instead of its rows. Every mapped GET route is walked on a
    /// real host with real data, so the same mistake on another route fails here before a screen sees it.
    /// </summary>
    [Fact]
    public async Task Every_mapped_get_route_answers_with_json_and_never_with_a_serialized_task()
    {
        await using var host = await Host.OpenAsync(Root);
        var bank = await host.FirstAccountAsync("asset");
        var uncheckedPaper = await host.UploadAsync(StatementCsv, "statement.csv");
        // Different content from the unchecked paper: the same bytes would be flagged Duplicate
        // at ingest and refused at Add (BG-182), and this walk only needs a staged batch.
        var waitingBatch = await host.AddStatementAsync(StatementCsv.Replace("01/02/2026", "02/02/2026")
            .Replace("01/05/2026", "02/05/2026").Replace("01/10/2026", "02/10/2026"), "second.csv", bank);

        var walked = 0;
        var answered = new List<string>();
        foreach (var route in host.GetRoutes())
        {
            walked++;
            var url = Host.Fill(route, uncheckedPaper, waitingBatch, bank);
            // The preview takes a required row count, so ask it for rows the way its screen does.
            if (url.Contains("/preview") && !url.Contains('?')) url += "?rows=12";
            var (ok, body) = await host.TryGetAsync(url);
            // A refusal is not the shape this guards: only a 200 can carry the serialized Task.
            if (!ok || !body.TrimStart().StartsWith('{')) continue;
            answered.Add(url);
            using var json = JsonDocument.Parse(body);
            Assert.False(json.RootElement.TryGetProperty("result", out _),
                $"{url} answered with a serialized task: {body}");
        }

        Assert.True(walked >= 20, $"only {walked} GET routes were walked");
        Assert.True(answered.Count >= 8, $"only {answered.Count} GET routes answered with JSON: {string.Join(", ", answered)}");
        // The route that broke must be one the walk really answered, or the guard proves nothing about it.
        Assert.Contains(answered, url => url.Contains("/preview"));
    }

    /// <summary>The full backend on a throwaway encrypted database: no fakes, no shortcuts past the wire.</summary>
    private sealed class Host : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly HttpClient _client;
        private readonly LaunchToken _token;

        private Host(WebApplication app, HttpClient client, LaunchToken token)
        {
            _app = app;
            _client = client;
            _token = token;
        }

        public static async Task<Host> OpenAsync(string root)
        {
            var args = new[]
            {
                "--contentRoot", root,
                "--Uploads:Directory", Path.Combine(root, "data", "user-assets"),
                "--Bookkeeping:InputDirectory", Path.Combine(root, "data", "input"),
                "--Exports:Directory", Path.Combine(root, "data", "exports"),
                "--ConnectionStrings:DefaultConnection=",
            };
            var app = BackendHost.Build(args, HostMode.Server, dataFolder: null);
            await app.StartAsync();
            var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
            var token = app.Services.GetRequiredService<LaunchToken>();
            var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            client.DefaultRequestHeaders.Add(LocalRequestGuardMiddleware.TokenHeader, token.Value);
            var host = new Host(app, client, token);
            await host.PostAsync("/api/books/setup", new { kind = "sole-proprietor" });
            await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
            return host;
        }

        public async Task<JsonElement> GetAsync(string route) => await Read(await _client.GetAsync(route), route);

        public async Task<(bool Ok, string Body)> TryGetAsync(string route)
        {
            var response = await _client.GetAsync(route);
            return (response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        /// <summary>Every GET route the app really maps, so the guard cannot miss a new one.</summary>
        public IReadOnlyList<string> GetRoutes()
            => ((IEndpointRouteBuilder)_app).DataSources.SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Where(endpoint => endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
                .Select(endpoint => "/" + (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/'))
                .Distinct()
                .ToList();

        /// <summary>Fills a route's ids with real ones, so the route has something to answer with.</summary>
        public static string Fill(string route, Guid paperId, Guid batchId, Guid accountId)
            => System.Text.RegularExpressions.Regex.Replace(route, @"\{([A-Za-z]+)(?::[a-z]+)?\}",
                match =>
                {
                    var name = match.Groups[1].Value.ToLowerInvariant();
                    if (name.Contains("batch")) return batchId.ToString();
                    if (name.Contains("account")) return accountId.ToString();
                    return paperId.ToString();
                });

        public async Task<JsonElement> PostAsync(string route, object? body = null)
            => await Read(await _client.PostAsJsonAsync(route, body ?? new { }), route);

        public async Task<JsonElement> PutAsync(string route, object? body = null)
            => await Read(await _client.PutAsJsonAsync(route, body ?? new { }), route);

        public async Task<Guid> FirstAccountAsync(string type)
            => (await GetAsync("/api/ledger/accounts")).EnumerateArray()
                .First(a => a.GetProperty("type").GetString() == type).GetProperty("accountId").GetGuid();

        public async Task<Guid> UploadAsync(string csv, string fileName)
        {
            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
            file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
            content.Add(file, "files", fileName);
            var ids = (await Read(await _client.PostAsync("/api/papers", content), "/api/papers")).GetProperty("ids");
            return ids.EnumerateArray().Single().GetGuid();
        }

        /// <summary>Kind and layout, the two steps the paper screen takes before Add.</summary>
        public async Task ConfirmAsync(Guid paper, string kind, (string Field, string[] Words)[] fields)
        {
            await PostAsync($"/api/papers/{paper}/kind", new { kindId = kind });
            var preview = await GetAsync($"/api/papers/{paper}/preview?rows=50");
            // The use case maps against the table with the most rows, so the map has to name that one.
            var table = preview.GetProperty("tables").EnumerateArray()
                .OrderByDescending(t => t.GetProperty("rows").GetArrayLength())
                .Select(t => t.GetProperty("headers").EnumerateArray().Select(h => (h.GetString() ?? "").ToLowerInvariant()).ToList())
                .First();
            var fieldMap = new Dictionary<string, object?>();
            foreach (var (field, words) in fields)
            {
                var column = table.FindIndex(header => words.Any(word => header.Contains(word)));
                Assert.True(column >= 0, $"no {field} column among [{string.Join(", ", table)}]");
                fieldMap[field] = new { column };
            }
            await PostAsync($"/api/papers/{paper}/template", new
            {
                templateId = (Guid?)null,
                name = "Fake layout",
                fieldMap,
                options = (object?)null,
            });
        }

        /// <summary>A statement paper taken all the way to a staged batch, and the batch id back.</summary>
        public async Task<Guid> AddStatementAsync(string csv, string fileName, Guid bank)
        {
            var paper = await UploadAsync(csv, fileName);
            await ConfirmAsync(paper, "statement", new[]
            {
                ("date", new[] { "date" }),
                ("description", new[] { "description", "details" }),
                ("amount", new[] { "amount" }),
                ("balance", new[] { "balance" }),
            });
            var added = await PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });
            Assert.Equal("import", added.GetProperty("destination").GetString());
            return added.GetProperty("batchId").GetGuid();
        }

        private static async Task<JsonElement> Read(HttpResponseMessage response, string route)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{route} answered {(int)response.StatusCode}: {text}");
            return JsonDocument.Parse(text).RootElement.Clone();
        }

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
