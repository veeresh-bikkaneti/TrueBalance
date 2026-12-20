using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-175 round 3, through the real HTTP host from fresh seeded books: decision 9 says the
/// cash-basis warning (open payables or receivables on cash-basis books) shows on all five
/// report views — P&L, balance sheet, trial balance, general ledger and the Schedule C map —
/// not just two of them. One unpaid bill is posted, then each view is asked as JSON and must
/// carry the warning in its warnings array.
/// </summary>
public sealed class CashBasisWarningRouteTests : IDisposable
{
    private const string CashWarning = "Cash basis: you have unpaid bills or money customers still owe recorded (Accounts Payable / Accounts Receivable). These numbers include them; on cash basis they count only when paid. Your preparer can adjust.";

    private static readonly string[] FiveViews =
    {
        "profit-and-loss", "balance-sheet", "trial-balance", "general-ledger", "schedule-c-map"
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-cash-warning", Guid.NewGuid().ToString("N"));

    public CashBasisWarningRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Unpaid_bill_warns_on_all_five_report_views()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var expense = accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == "expense")
            .GetProperty("accountId").GetGuid();
        var payable = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "2000")
            .GetProperty("accountId").GetGuid();

        // One bill received and not yet paid: the expense is booked, Accounts Payable stays open.
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "Unpaid bill",
            lines = new[]
            {
                new { accountId = expense, amount = 70.00m },
                new { accountId = payable, amount = -70.00m },
            },
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");

        // The seeded books read cash basis unless the book settings say otherwise.
        foreach (var view in FiveViews)
        {
            var report = await host.GetAsync($"/api/reports/{view}?year=2026&format=json");
            var warnings = report.GetProperty("warnings").EnumerateArray()
                .Select(w => w.GetString() ?? string.Empty).ToList();
            Assert.Contains(CashWarning, warnings);
        }
    }

    [Fact]
    public async Task No_unpaid_bill_means_no_cash_warning_on_any_view()
    {
        await using var host = await TestHost.OpenAsync(_root);

        foreach (var view in FiveViews)
        {
            var report = await host.GetAsync($"/api/reports/{view}?year=2026&format=json");
            var warnings = report.GetProperty("warnings").EnumerateArray()
                .Select(w => w.GetString() ?? string.Empty).ToList();
            Assert.DoesNotContain(warnings, w => w.Contains("Cash basis", StringComparison.Ordinal));
        }
    }
}
