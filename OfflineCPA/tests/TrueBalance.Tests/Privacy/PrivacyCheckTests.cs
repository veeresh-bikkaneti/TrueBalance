using System.Net;
using System.Net.Http.Json;
using System.Text;
using Application.Interfaces;
using Application.Privacy;
using Application.Uploads;
using Backend.Endpoints;
using Infrastructure.Papers.Readers;
using Infrastructure.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Privacy;

public class PrivacyCheckTests
{
    private const string W9Name = "w9-papers.pdf";
    private const string StatementName = "stmt-sample.csv";

    [Fact]
    public async Task Summary_counts_each_kind_and_the_json_has_no_raw_value_or_file_name()
    {
        var w9 = Guid.NewGuid();
        var statement = Guid.NewGuid();
        var vault = new MemoryVault(unlocked: true);
        vault.Files[(w9, ".pdf")] = Encoding.UTF8.GetBytes(
            "Form W-9\nName Sample Person\nSSN " + FakePii.SsnFormatted + "\nAddress " + FakePii.StreetAddress + "\n");
        vault.Files[(statement, ".csv")] = Encoding.UTF8.GetBytes(
            "2024-11-25 TRANSFER TO ACCT " + FakePii.AccountNumberA + "\n" +
            "2024-11-26 PAYMENT TO " + FakePii.Phone + "\n" +
            "2024-11-27 INVOICE FROM " + FakePii.Email + "\n");

        await using var app = await StartAsync(vault, new PlainText());
        var body = await (await app.GetTestClient().GetAsync($"/api/privacy/checks?uploads={w9},{statement}")).Content
            .ReadAsStringAsync();

        Assert.DoesNotContain(FakePii.SsnFormatted, body);
        Assert.DoesNotContain(FakePii.SsnBare, body);
        Assert.DoesNotContain(FakePii.AccountNumberA, body);
        Assert.DoesNotContain(FakePii.Phone, body);
        Assert.DoesNotContain(FakePii.PhoneBracketed, body);
        Assert.DoesNotContain(FakePii.Email, body);
        Assert.DoesNotContain(FakePii.StreetAddress, body);
        Assert.DoesNotContain(W9Name, body);
        Assert.DoesNotContain(StatementName, body);

        var summary = await app.GetTestClient().GetAsync($"/api/privacy/checks?uploads={w9},{statement}");
        var parsed = await summary.Content.ReadFromJsonAsync<PrivacyCheckSummary>();
        Assert.NotNull(parsed);
        Assert.Equal(2, parsed.Total.Files);

        var form = Assert.Single(parsed.Files, file => file.UploadId == w9);
        Assert.Equal(1, form.Counts.TaxIds.Found);
        Assert.Equal(1, form.Counts.TaxIds.Masked);
        Assert.Equal(1, form.Counts.Addresses.Found);
        Assert.Equal(1, form.Counts.Addresses.Masked);
        Assert.Equal(0, form.Counts.AccountNumbers.Found);
        Assert.Equal(0, form.Counts.PhoneNumbers.Found);
        Assert.Equal(0, form.Counts.Emails.Found);
        Assert.Contains(form.Preview, item => item.Kind == "Tax ID" && item.Last4 == "6789" && item.Token.Contains("****6789", StringComparison.Ordinal));
        Assert.Contains(form.Preview, item => item.Kind == "Address" && item.Last4 == string.Empty);

        var rows = Assert.Single(parsed.Files, file => file.UploadId == statement);
        Assert.Equal(1, rows.Counts.AccountNumbers.Found);
        Assert.Equal(1, rows.Counts.AccountNumbers.Masked);
        Assert.Equal(1, rows.Counts.PhoneNumbers.Found);
        Assert.Equal(1, rows.Counts.Emails.Found);
        Assert.Equal(0, rows.Counts.TaxIds.Found);
        Assert.Equal("0123", Assert.Single(rows.Preview, item => item.Kind == "Account number").Last4);

        Assert.Equal(1, parsed.Total.Counts.TaxIds.Found);
        Assert.Equal(1, parsed.Total.Counts.AccountNumbers.Masked);
        Assert.Equal(1, parsed.Total.Counts.Addresses.Found);
        Assert.Equal(1, parsed.Total.Counts.PhoneNumbers.Masked);
        Assert.Equal(1, parsed.Total.Counts.Emails.Found);
    }

    [Fact]
    public async Task Locked_vault_returns_the_locked_error()
    {
        await using var app = await StartAsync(new MemoryVault(unlocked: false), new PlainText());
        var response = await app.GetTestClient().GetAsync($"/api/privacy/checks?uploads={Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("{\"error\":\"Unlock the books first.\"}", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_file_name_in_the_query_is_refused_and_not_repeated()
    {
        await using var app = await StartAsync(new MemoryVault(unlocked: true), new PlainText());
        var response = await app.GetTestClient().GetAsync("/api/privacy/checks?uploads=" + Uri.EscapeDataString(W9Name));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("{\"error\":\"One of the upload ids could not be read.\"}", body);
        Assert.DoesNotContain(W9Name, body);
    }

    [Fact]
    public async Task Csv_statement_is_read_by_the_parser_and_the_account_number_stays_out_of_the_json()
    {
        var id = Guid.NewGuid();
        var vault = new MemoryVault(unlocked: true);
        vault.Files[(id, ".csv")] = Encoding.UTF8.GetBytes(
            "date,description,amount\n2024-11-25,TRANSFER TO ACCT " + FakePii.AccountNumberA + ",-12.50\n");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IDocumentVault>(vault);
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        builder.Services.AddSingleton<IStatementImporter>(new ReaderStatementImporter(new CsvPaperReader(), ".csv"));
        new PrivacyEndpoints().AddServices(builder.Services);
        await using var app = builder.Build();
        new PrivacyEndpoints().Map(app);
        await app.StartAsync();

        var response = await app.GetTestClient().GetAsync($"/api/privacy/checks?uploads={id}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(FakePii.AccountNumberA, body);
        Assert.DoesNotContain(StatementName, body);
        var parsed = await response.Content.ReadFromJsonAsync<PrivacyCheckSummary>();
        Assert.Equal(1, parsed!.Files[0].Counts.AccountNumbers.Found);
        Assert.Equal(1, parsed.Files[0].Counts.AccountNumbers.Masked);
    }

    private static async Task<WebApplication> StartAsync(MemoryVault vault, IUploadText text)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IDocumentVault>(vault);
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        builder.Services.AddSingleton(text);
        new PrivacyEndpoints().AddServices(builder.Services);
        var app = builder.Build();
        new PrivacyEndpoints().Map(app);
        await app.StartAsync();
        return app;
    }

    private sealed class PlainText : IUploadText
    {
        public async Task<string?> ReadAsync(Stream content, string extension, CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(content, leaveOpen: true);
            return await reader.ReadToEndAsync(cancellationToken);
        }
    }

    private sealed class MemoryVault(bool unlocked) : IDocumentVault
    {
        public Dictionary<(Guid Id, string Extension), byte[]> Files { get; } = new();

        public bool IsUnlocked => unlocked;

        public Task<StoredUpload> SaveAsync(Stream content, long length, string originalFileName, string? contentType,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(Guid documentId, string extension, CancellationToken cancellationToken = default)
        {
            if (!IsUnlocked)
            {
                throw new VaultLockedException();
            }

            return Task.FromResult(Files.TryGetValue((documentId, extension), out var bytes)
                ? (Stream?)new MemoryStream(bytes)
                : null);
        }
    }
}
