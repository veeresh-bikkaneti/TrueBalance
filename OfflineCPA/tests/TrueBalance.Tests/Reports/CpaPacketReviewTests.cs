using System.IO.Compression;
using System.Text;
using Application.Charts;
using Application.Interfaces;
using Application.Reports;
using Application.Vendors;
using ClosedXML.Excel;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Reporting;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Vendors;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reports;

/// <summary>CPA review fixes: meals at 50% on the tax-line summary, ledger status and reversal columns, event log, periods in the README, date cells.</summary>
public class CpaPacketReviewTests
{
    private const int Year = 2026;
    private static readonly DateTime Now = new(Year, 6, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Day = new(Year, 6, 15);

    [Fact]
    public async Task Tax_line_summary_deducts_half_of_meals_shows_the_gross_and_asks_the_map_for_the_year_asked()
    {
        var period = YearPeriod();
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var revenue = new Account { Code = "4000", Name = "Fake Revenue", Type = AccountType.Revenue, TaxLineId = "SCHC-1" };
        var meals = new Account { Code = "6000", Name = "Fake Meals", Type = AccountType.Expense, TaxLineId = "SCHC-24B", IsMeals = true };
        var supplies = new Account { Code = "6100", Name = "Fake Supplies", Type = AccountType.Expense, TaxLineId = "SCHC-22" };
        var unmapped = new Account { Code = "6200", Name = "Fake Other", Type = AccountType.Expense };
        var store = StoreWith(period, new[] { checking, revenue, meals, supplies, unmapped });
        await PostAsync(store, period, (checking.Id, 1000m), (revenue.Id, -1000m));
        await PostAsync(store, period, (meals.Id, 101m), (checking.Id, -101m));
        await PostAsync(store, period, (supplies.Id, 40m), (checking.Id, -40m));
        await PostAsync(store, period, (unmapped.Id, 15m), (checking.Id, -15m));
        var maps = new RecordingTaxMaps();

        var tax = (await UseCase(store, maps).HandleAsync(new ReportQuery(ReportKind.TaxLineSummary, Year))).Report;

        var line = Assert.Single(tax.Rows, r => r[0] == "SCHC-24B");
        Assert.Equal("50.50", line[2]);
        Assert.Contains("101.00", line[1]);
        Assert.Contains("50%", line[1]);
        Assert.Equal("40.00", Assert.Single(tax.Rows, r => r[0] == "SCHC-22")[2]);
        Assert.Equal("1000.00", Assert.Single(tax.Rows, r => r[1] == "Total income (tax lines only)")[2]);
        Assert.Equal("90.50", Assert.Single(tax.Rows, r => r[1] == "Total expenses (tax lines only, deductible share)")[2]);
        Assert.Equal("909.50", Assert.Single(tax.Rows, r => r[1] == "Net income (tax lines only)")[2]);
        // An account with no tax line is named apart, so the totals never pass for the profit and loss.
        Assert.Equal("15.00", Assert.Single(tax.Rows, r => r[1] == "Expenses not on a tax line (not deductible until mapped)")[2]);
        Assert.DoesNotContain(tax.Rows, r => r[1] == "Income not on a tax line");
        Assert.Equal(Year, maps.LastYear);
    }

    [Fact]
    public async Task General_ledger_shows_status_and_the_entry_a_reversal_reverses()
    {
        var period = YearPeriod();
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var revenue = new Account { Code = "4000", Name = "Fake Revenue", Type = AccountType.Revenue };
        var store = StoreWith(period, new[] { checking, revenue });
        var original = JournalEntry.CreateDraft(Day, "Fake sale", period,
            new[] { Posting.Create(checking.Id, 80m), Posting.Create(revenue.Id, -80m) }, Now);
        original.Post(period, Now);
        await store.AddEntryAsync(original);
        var reversal = original.Reverse(period, Day, "Fake reversal", Now);
        await store.AddEntryAsync(reversal);

        var gl = (await UseCase(store, new RecordingTaxMaps()).HandleAsync(new ReportQuery(ReportKind.GeneralLedger, Year))).Report;
        var status = gl.Columns.ToList().IndexOf("Status");
        var reverses = gl.Columns.ToList().IndexOf("Reverses");

        Assert.All(gl.Rows.Where(r => r[1] == original.Id.ToString()), r =>
        {
            Assert.Equal("Reversed", r[status]);
            Assert.Equal(string.Empty, r[reverses]);
        });
        Assert.All(gl.Rows.Where(r => r[1] == reversal.Id.ToString()), r =>
        {
            Assert.Equal("Posted", r[status]);
            Assert.Equal(original.Id.ToString(), r[reverses]);
        });
    }

    [Fact]
    public async Task The_event_log_shows_and_filters_the_local_date_of_an_action()
    {
        var store = StoreWith(YearPeriod("Fake Period 2026"), Array.Empty<Account>());
        // 11:30 PM Dec 31 2026 in Chicago; the UTC date is already Jan 1 2027.
        var at = new DateTime(2027, 1, 1, 5, 30, 0, DateTimeKind.Utc);
        await store.AppendAuditAsync(LedgerAuditRecord.For(LedgerAction.PeriodLocked, "PeriodLocked", "local", at, null, null, "Locked a fake period"));
        var clock = new Ledger.FakeClock(at, TimeZoneInfo.FindSystemTimeZoneById("America/Chicago"));

        var log = (await UseCase(store, new RecordingTaxMaps(), clock).HandleAsync(new ReportQuery(ReportKind.EventLog, 2026))).Report;

        Assert.Equal("2026-12-31 23:30", Assert.Single(log.Rows)[0]);
    }

    [Fact]
    public async Task Packet_has_an_event_log_and_a_readme_that_lists_periods_with_locks_and_one_reconcile_notice()
    {
        var period = YearPeriod("Fake Period 2026");
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var revenue = new Account { Code = "4000", Name = "Fake Revenue", Type = AccountType.Revenue };
        var store = StoreWith(period, new[] { checking, revenue });
        await PostAsync(store, period, (checking.Id, 80m), (revenue.Id, -80m));
        period.Lock(Now);
        await store.AppendAuditAsync(LedgerAuditRecord.For(LedgerAction.PeriodLocked, "PeriodLocked", "local", Now, null, period.Id, "Locked a fake period"));
        var packet = new CpaPacketExporter(UseCase(store, new RecordingTaxMaps(), new Ledger.FakeClock(Now)), new ReportFileExporter(), store);

        using var archive = new ZipArchive(new MemoryStream(await packet.BuildPacketAsync(Year)), ZipArchiveMode.Read);
        var readme = await ReadAsync(archive, "README.txt");
        var log = await ReadAsync(archive, "event-log.csv");

        Assert.Contains("- Fake Period 2026: locked", readme);
        // The label and the date range are on the .xlsx and the screen; the .csv stays a plain table.
        Assert.Contains("Each .xlsx carries the title, the date range and the basis label; each .csv is the table only.", readme);
        Assert.Equal(1, readme.Split("not reconciled", StringSplitOptions.None).Length - 1);
        Assert.Contains("Date,Entry date,Period,Action,Details", log);
        Assert.Contains("PeriodLocked", log);
        Assert.Contains("2026-06-15 12:00", log);
        Assert.NotNull(archive.GetEntry("event-log.xlsx"));
    }

    [Fact]
    public async Task Xlsx_date_cells_are_dates_and_ids_stay_text()
    {
        var report = new ReportData("demo", "Demo", "2026", new[] { "Date", "Entry", "Memo" },
            new IReadOnlyList<string>[] { new[] { "2026-06-15", "0b4c2d1e-0000-0000-0000-000000000001", "=1+1" } });

        using var workbook = new XLWorkbook(new MemoryStream(await new ReportFileExporter().ExportXlsxAsync(report)));
        var sheet = workbook.Worksheets.First();

        Assert.Equal(XLDataType.DateTime, sheet.Cell(5, 1).DataType);
        Assert.Equal(new DateTime(2026, 6, 15), sheet.Cell(5, 1).GetDateTime());
        Assert.Equal(XLDataType.Text, sheet.Cell(5, 2).DataType);
        Assert.False(sheet.Cell(5, 3).HasFormula);
    }

    private static async Task<string> ReadAsync(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name);
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry.Open());
        return await reader.ReadToEndAsync();
    }

    private static async Task PostAsync(InMemoryLedgerStore store, Period period, params (Guid AccountId, decimal Amount)[] lines)
    {
        var entry = JournalEntry.CreateDraft(Day, "Fake memo", period,
            lines.Select(l => Posting.Create(l.AccountId, l.Amount)).ToList(), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
    }

    private static BuildReport UseCase(InMemoryLedgerStore store, RecordingTaxMaps maps, Application.Interfaces.IClock? clock = null)
        => new(store, new FakeImportStore(), new Settings(), maps, new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), maps), new Fakes.FakePaperStore(), clock: clock);

    private sealed class Settings : IBookSettingsStore
    {
        // The book is saved for another year on purpose: the report must use the year asked for.
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "sole-proprietor", TaxYear = Year - 1 });
    }

    private sealed class RecordingTaxMaps : ITaxMapCatalog
    {
        public int LastYear { get; private set; }

        public TaxMap Find(string chart, int taxYear)
        {
            LastYear = taxYear;
            return new TaxMap(chart, taxYear, new List<string>(), new HashSet<string>(), new Dictionary<string, string>(),
                new Dictionary<string, string> { ["SCHC-24B"] = "Line 24b: Deductible meals" });
        }

        public int LatestYear(string chart) => Year;

        public IReadOnlyList<int> YearsFor(string chart) => [Year];

        public decimal Form1099Threshold(int taxYear) => 2000m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 0m;
            sourceUrl = null;
            return false;
        }
    }
}
