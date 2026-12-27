using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>BG-286 through the real host: a skipped line is typed in by hand, and it can never post twice.</summary>
public sealed class SkippedLineRouteTests : IDisposable
{
    private const string Line = "<p>Carried in deposit 2025-12-31 250.00</p>";
    private const string Table = "<table><tr><th>Date</th><th>Description</th><th>Amount</th></tr>"
        + "<tr><td>2026-01-02</td><td>Sample shop</td><td>-4.50</td></tr>"
        + "<tr><td>2026-01-05</td><td>Client payment</td><td>200.00</td></tr></table>";
    private const string TwinCsv = "Date,Description,Amount\n2025-12-31,Carried in deposit,250.00\n2025-12-30,Other sale,31.00\n";
    private static readonly object Typed = new { date = "2025-12-31", description = "Carried in deposit", moneyIn = true, amount = 250.00m };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-skipped-line", Guid.NewGuid().ToString("N"));

    public SkippedLineRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_typed_line_joins_the_rows_to_check_and_is_added_once()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await PaperAsync(host);
        Assert.Single(Skipped(await ReviewAsync(host, paper)));

        await host.PostAsync($"/api/papers/{paper}/skipped-lines/0", Typed);

        var review = await ReviewAsync(host, paper);
        Assert.Empty(Skipped(review));
        Assert.Equal(3, review.GetProperty("records").GetArrayLength());
        var read = review.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("title").GetString() == "Every line read");
        Assert.Equal("passed", read.GetProperty("status").GetString(), ignoreCase: true);
        Assert.Contains("\"2025-12-31\"", review.GetProperty("records").GetRawText());
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostResponseAsync($"/api/papers/{paper}/skipped-lines/0", Typed)).StatusCode);

        var rows = await RowsAsync(host, await AddAsync(host, paper));
        Assert.Equal(3, rows.Count);
        Assert.Contains(rows, r => r.GetProperty("amount").GetDecimal() == 250m && r.GetRawText().Contains("2025-12-31"));
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostResponseAsync($"/api/papers/{paper}/skipped-lines/0", Typed)).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_same_line_on_another_statement_is_a_repeat_in_either_order(bool typedFirst)
    {
        await using var host = await TestHost.OpenAsync(_root);
        async Task<Guid> ByHand()
        {
            var paper = await PaperAsync(host);
            await host.PostAsync($"/api/papers/{paper}/skipped-lines/0", Typed);
            return await AddAsync(host, paper);
        }
        async Task<Guid> Twin() => await host.AddStatementAsync(await host.UploadAsync(TwinCsv, "older.csv"), await BankAsync(host));

        var first = typedFirst ? await ByHand() : await Twin();
        var firstRow = (await RowsAsync(host, first)).Single(r => r.GetProperty("amount").GetDecimal() == 250m);
        await host.PostAsync($"/api/imports/rows/{firstRow.GetProperty("id").GetGuid()}/post", new { categoryAccountId = await AccountAsync(host, "4") });
        var second = typedFirst ? await Twin() : await ByHand();

        var repeat = (await RowsAsync(host, second)).Single(r => r.GetProperty("amount").GetDecimal() == 250m);
        Assert.Equal("duplicate", repeat.GetProperty("status").GetString(), ignoreCase: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostResponseAsync(
            $"/api/imports/rows/{repeat.GetProperty("id").GetGuid()}/post", new { categoryAccountId = await AccountAsync(host, "4") })).StatusCode);
    }

    [Theory]
    [InlineData("999.00", "warning", "warning")]
    [InlineData("295.50", "passed", "notChecked")]
    public async Task A_typed_line_never_changes_what_the_printed_balance_says(string lastBalance, string printed, string expected)
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync($"<html><body>{Line}<table><tr><th>Date</th><th>Description</th><th>Amount</th><th>Balance</th></tr>"
            + "<tr><td>2026-01-02</td><td>Sample shop</td><td>-4.50</td><td>95.50</td></tr>"
            + $"<tr><td>2026-01-05</td><td>Client payment</td><td>200.00</td><td>{lastBalance}</td></tr></table></body></html>", "bank.html");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake layout with a balance",
            fieldMap = new { date = new { column = 0 }, description = new { column = 1 }, amount = new { column = 2 }, balance = new { column = 3 } },
            options = (object?)null
        });
        async Task<JsonElement> BalanceAsync() => (await host.GetAsync($"/api/papers/{paper}/review?bankAccountId={await BankAsync(host)}")).GetProperty("checks").EnumerateArray()
            .Single(c => c.GetProperty("title").GetString() == "Balance adds up");
        Assert.Equal(printed, (await BalanceAsync()).GetProperty("status").GetString(), ignoreCase: true);

        await host.PostAsync($"/api/papers/{paper}/skipped-lines/0", Typed);

        var after = await BalanceAsync();
        Assert.Equal(expected, after.GetProperty("status").GetString(), ignoreCase: true);
        if (expected == "notChecked") Assert.Contains("1 line at the top has no balance", after.GetRawText());
        var rows = await RowsAsync(host, await AddAsync(host, paper));
        Assert.Equal(expected == "warning", rows.All(r => r.GetProperty("balanceCheckFailed").GetBoolean()));
    }

    [Fact]
    public async Task A_mistyped_line_is_taken_back_and_typed_again_until_the_paper_is_added()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await PaperAsync(host);
        var route = $"/api/papers/{paper}/skipped-lines/0";
        Assert.Equal(HttpStatusCode.BadRequest, (await host.DeleteResponseAsync(route)).StatusCode);
        await host.PostAsync(route, new { date = "2025-12-31", description = "Carried in deposit", moneyIn = true, amount = 2500m });

        var typed = Assert.Single((await ReviewAsync(host, paper)).GetProperty("handLines").EnumerateArray());
        Assert.Equal(0, typed.GetProperty("line").GetInt32());
        Assert.Equal(2500m, typed.GetProperty("amount").GetDecimal());
        Assert.Equal(HttpStatusCode.OK, (await host.DeleteResponseAsync(route)).StatusCode);

        var review = await ReviewAsync(host, paper);
        Assert.Single(Skipped(review));
        Assert.Empty(review.GetProperty("handLines").EnumerateArray());
        Assert.Equal(2, review.GetProperty("records").GetArrayLength());

        await host.PostAsync(route, Typed);
        var rows = await RowsAsync(host, await AddAsync(host, paper));
        Assert.Equal(new[] { -4.50m, 200m, 250m }, rows.Select(r => r.GetProperty("amount").GetDecimal()).Order());
        Assert.Equal(HttpStatusCode.BadRequest, (await host.DeleteResponseAsync(route)).StatusCode);
        Assert.Empty((await ReviewAsync(host, paper)).GetProperty("handLines").EnumerateArray());
    }

    [Fact]
    public async Task A_paper_marked_added_with_no_rows_on_file_can_still_lose_a_mistyped_line()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await PaperAsync(host);
        var route = $"/api/papers/{paper}/skipped-lines/0";
        await host.PostAsync(route, new { date = "2025-12-31", description = "Carried in deposit", moneyIn = true, amount = 2500m });
        await host.WithServicesAsync(async services =>
        {
            var store = (Application.Papers.Ports.IPaperStore)services.GetService(typeof(Application.Papers.Ports.IPaperStore))!;
            (await store.FindAsync(paper, default))!.ReadyStage = Domain.Entities.PaperStageState.Done;
            await store.SaveChangesAsync(default);
            return true;
        });

        Assert.Equal(HttpStatusCode.OK, (await host.DeleteResponseAsync(route)).StatusCode);
        await host.PostAsync(route, Typed);

        var rows = await RowsAsync(host, await AddAsync(host, paper));
        Assert.Equal(new[] { -4.50m, 200m, 250m }, rows.Select(r => r.GetProperty("amount").GetDecimal()).Order());
    }

    [Fact]
    public async Task Nothing_missing_is_guessed_and_a_wrong_line_is_refused()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await PaperAsync(host);
        foreach (var (line, body) in new (int, object)[]
                 {
                     (0, new { description = "Deposit", moneyIn = true, amount = 1m }),
                     (0, new { date = "2025-12-31", moneyIn = true, amount = 1m }),
                     (0, new { date = "2025-12-31", description = "Deposit", amount = 1m }),
                     (0, new { date = "2025-12-31", description = "Deposit", moneyIn = true }),
                     (0, new { date = "2025-12-31", description = "Deposit", moneyIn = true, amount = -1m }),
                     (0, new { date = "2025-12-31", description = "Deposit", moneyIn = true, amount = 1.234m }),
                     (7, Typed)
                 })
            Assert.Equal(HttpStatusCode.BadRequest, (await host.PostResponseAsync($"/api/papers/{paper}/skipped-lines/{line}", body)).StatusCode);
        Assert.Equal(2, (await ReviewAsync(host, paper)).GetProperty("records").GetArrayLength());
    }

    private static async Task<Guid> PaperAsync(TestHost host)
    {
        var paper = await host.UploadAsync($"<html><body>{Line}{Table}</body></html>", "bank.html");
        await host.SaveStatementTemplateAsync(paper);
        return paper;
    }

    private static Task<JsonElement> ReviewAsync(TestHost host, Guid paper) => host.GetAsync($"/api/papers/{paper}/review");

    private static List<JsonElement> Skipped(JsonElement review) => review.GetProperty("notRead").EnumerateArray()
        .Where(l => l.GetProperty("skippedLine").ValueKind == JsonValueKind.Number).ToList();

    private static async Task<Guid> AccountAsync(TestHost host, string start) => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
        .First(a => a.GetProperty("code").GetString()!.StartsWith(start, StringComparison.Ordinal)).GetProperty("accountId").GetGuid();

    private static Task<Guid> BankAsync(TestHost host) => AccountAsync(host, "1000");

    private static async Task<Guid> AddAsync(TestHost host, Guid paper)
        => (await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = await BankAsync(host) })).GetProperty("batchId").GetGuid();

    private static async Task<List<JsonElement>> RowsAsync(TestHost host, Guid batch)
        => (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Select(r => r.GetProperty("row")).ToList();
}
