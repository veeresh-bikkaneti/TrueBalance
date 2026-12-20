using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-198 round 5, through the real HTTP host from fresh seeded books: the reports warning about
/// unposted staged rows read "an address(s) have not been posted to the ledger", because the
/// warning sentence was run through the PII masker and the street detector read "12 staged
/// statement row" as an address. Warnings are the app's own words, so they reach the screen whole.
/// </summary>
public sealed class ReportWarningTextRouteTests : IDisposable
{
    private const string UnpostedWarning = "1 staged statement row(s) have not been posted to the ledger.";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-report-warning", Guid.NewGuid().ToString("N"));

    public ReportWarningTextRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Unposted_staged_row_warning_reads_whole_on_the_route()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        // One staged statement row, never posted, so the report warns about it.
        var csv = "Date,Description,Amount\n01/05/2026,Coffee,-4.50\n";
        var paper = await host.UploadAsync(csv, "january-checking.csv");
        await host.AddStatementAsync(paper, bank);

        var report = await host.GetAsync("/api/reports/profit-and-loss?year=2026&format=json");
        var warnings = report.GetProperty("warnings").EnumerateArray()
            .Select(w => w.GetString() ?? string.Empty).ToList();

        Assert.Contains(UnpostedWarning, warnings);
        // No mask token and no humanized stand-in anywhere in our own sentence.
        Assert.DoesNotContain(warnings, w => w.Contains("ADDR", StringComparison.Ordinal)
            || w.Contains("an address", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Warning_clears_once_every_staged_row_is_posted_or_already_in_the_books()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var supplies = await host.FirstAccountAsync("expense");

        // The owner's statement, posted row by row the way SortScreen loops the post route.
        var csv = "Date,Description,Amount\n01/05/2026,Coffee shop,-4.50\n01/06/2026,Office supplies,-9.00\n";
        var first = await host.AddStatementAsync(await host.UploadAsync(csv, "january-checking.csv"), bank);
        foreach (var envelope in (await host.GetAsync($"/api/imports/{first}/rows")).EnumerateArray())
        {
            var row = envelope.GetProperty("row");
            await host.PostAsync($"/api/imports/rows/{row.GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = supplies, reviewed = true });
        }

        // A second statement whose date range overlaps the first: its copy of the posted row is flagged
        // a duplicate, so that row is already in the books and is not waiting for anyone.
        var overlap = "Date,Description,Amount\n01/06/2026,Office supplies,-9.00\n02/03/2026,Coffee shop,-6.00\n";
        var second = await host.AddStatementAsync(await host.UploadAsync(overlap, "overlap-checking.csv"), bank);
        var secondRows = (await host.GetAsync($"/api/imports/{second}/rows")).EnumerateArray().ToList();
        Assert.Contains(secondRows, e => e.GetProperty("row").GetProperty("status").GetString() == "duplicate");
        foreach (var envelope in secondRows.Where(e => e.GetProperty("row").GetProperty("status").GetString() == "pending"))
            await host.PostAsync($"/api/imports/rows/{envelope.GetProperty("row").GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = supplies, reviewed = true });

        foreach (var route in new[] { "profit-and-loss", "schedule-c-map" })
        {
            var report = await host.GetAsync($"/api/reports/{route}?year=2026&format=json");
            var warnings = report.GetProperty("warnings").EnumerateArray()
                .Select(w => w.GetString() ?? string.Empty).ToList();
            Assert.DoesNotContain(warnings, w => w.Contains("have not been posted", StringComparison.Ordinal));
        }
    }
}
