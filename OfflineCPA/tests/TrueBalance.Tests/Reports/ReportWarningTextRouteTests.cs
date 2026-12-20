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
}
