using Application.Charts;
using Application.Reports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using TrueBalance.Tests.Contract;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Vendors;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-136: no Schedule C / tax-category mapping report existed. The report lists every income and
/// expense account with activity, the tax line it feeds, what was recorded and the deductible share
/// (meals at 50%, IRS Pub 463), names the accounts still not on a line, and totals each line.
/// </summary>
public class ScheduleCMapTests
{
    private const int Year = 2026;
    private static readonly DateTime Now = new(Year, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task The_schedule_c_map_route_answers_over_HTTP()
    {
        var root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-map", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var host = await TestHost.OpenAsync(root);
            var response = await host.GetAsync($"/api/reports/schedule-c-map?year={Year}&format=json");
            Assert.Equal("Schedule C mapping by account", response.GetProperty("report").GetProperty("title").GetString());
            var columns = response.GetProperty("report").GetProperty("columns").EnumerateArray().Select(c => c.GetString()).ToArray();
            Assert.Contains("Deductible", columns);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Every_account_names_its_line_and_meals_show_the_half_share()
    {
        var period = YearPeriod();
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var sales = new Account { Code = "4000", Name = "Fake Sales", Type = AccountType.Revenue, TaxLineId = "SCHC-1" };
        var supplies = new Account { Code = "5000", Name = "Fake Supplies", Type = AccountType.Expense, TaxLineId = "SCHC-22" };
        var meals = new Account { Code = "5100", Name = "Fake Meals", Type = AccountType.Expense, TaxLineId = "SCHC-24B", IsMeals = true };
        var unmapped = new Account { Code = "5200", Name = "Fake Unmapped", Type = AccountType.Expense };
        var store = StoreWith(period, new[] { checking, sales, supplies, meals, unmapped });

        void Post(params (Account account, decimal amount)[] lines)
        {
            var entry = JournalEntry.CreateDraft(new DateOnly(Year, 6, 15), "Fake memo", period,
                lines.Select(l => Posting.Create(l.account.Id, l.amount, "Fake memo")).ToList(), Now);
            entry.Post(period, Now);
            store.AddEntryAsync(entry).Wait();
        }

        Post((checking, 500m), (sales, -500m));
        Post((supplies, 100m), (checking, -100m));
        Post((meals, 80m), (checking, -80m));
        Post((unmapped, 40m), (checking, -40m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));

        // Category to line, with the recorded figure and the deductible share beside it.
        var salesRow = Assert.Single(report.Report.Rows, r => r[0] == "4000");
        Assert.Equal("SCHC-1", salesRow[2]);
        Assert.Equal("500.00", salesRow[4]);
        Assert.Equal("500.00", salesRow[5]);
        var mealsRow = Assert.Single(report.Report.Rows, r => r[0] == "5100");
        Assert.Equal("SCHC-24B", mealsRow[2]);
        Assert.Equal("80.00", mealsRow[4]);
        Assert.Equal("40.00", mealsRow[5]); // meals recorded at 100%, deductible at 50%
        // An account with no line is named, not silently dropped, and stays out of the line totals.
        var unmappedRow = Assert.Single(report.Report.Rows, r => r[0] == "5200");
        Assert.Equal("", unmappedRow[2]);
        Assert.Equal("40.00", unmappedRow[4]);
        // Line totals and the grand totals (unmapped money is named apart, never folded in).
        Assert.Contains(report.Report.Rows, r => r[2] == "SCHC-22" && r[1].Contains("Line total") && r[5] == "100.00");
        Assert.Contains(report.Report.Rows, r => r[1] == "Total expenses (deductible share)" && r[5] == "140.00"); // 100 + 40 (meals half)
        Assert.Contains(report.Report.Rows, r => r[1] == "Total income (deductible share)" && r[5] == "500.00");
        Assert.Contains(report.Report.Rows, r => r[1] == "Expenses not on a tax line" && r[4] == "40.00");
    }

    private static BuildReport UseCase(InMemoryLedgerStore store)
        => new(store, new FakeImportStore(), new SolePropSettings(), new SolePropTaxMaps(), new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Application.Vendors.Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), new SolePropTaxMaps()));

    private sealed class SolePropSettings : Application.Interfaces.IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken ct = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "sole-proprietor", TaxYear = Year });
    }

    private sealed class SolePropTaxMaps : Application.Interfaces.ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(
            chart, taxYear,
            new HashSet<string> { "SCHC-1", "SCHC-22", "SCHC-24B" },
            new Dictionary<string, string> { ["4000"] = "SCHC-1", ["5000"] = "SCHC-22", ["5100"] = "SCHC-24B" },
            new Dictionary<string, string>
            {
                ["SCHC-1"] = "Line 1: Gross receipts or sales",
                ["SCHC-22"] = "Line 22: Supplies",
                ["SCHC-24B"] = "Line 24b: Deductible meals",
            });
        public int LatestYear(string chart) => Year;
        public IReadOnlyList<int> YearsFor(string chart) => new[] { Year };
        public decimal Form1099Threshold(int taxYear) => 2000m;
        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 2000m;
            sourceUrl = "https://www.irs.gov/pub/irs-pdf/i1099mec.pdf";
            return taxYear == Year;
        }
    }
}
