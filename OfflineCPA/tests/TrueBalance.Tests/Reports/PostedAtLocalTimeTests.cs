using Application.Charts;
using Application.Interfaces;
using Application.Reports;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Vendors;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reports;

/// <summary>BG-390: the "Posted at" cell shows the PC's local time, not the stored UTC instant. Fake data only.</summary>
public class PostedAtLocalTimeTests
{
    [Fact]
    public async Task Posted_at_cell_shows_chicago_time_for_a_utc_instant()
    {
        var period = YearPeriod();
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var revenue = new Account { Code = "4000", Name = "Fake Revenue", Type = AccountType.Revenue };
        var store = StoreWith(period, new[] { checking, revenue });
        // 2027-01-01T05:30Z is Dec 31 2026 11:30 PM in Chicago; 06:30Z is Jan 1 2027 12:30 AM.
        await PostAsync(store, period, checking, revenue, new DateTime(2027, 1, 1, 5, 30, 0, DateTimeKind.Utc), "Fake late sale");
        await PostAsync(store, period, checking, revenue, new DateTime(2027, 1, 1, 6, 30, 0, DateTimeKind.Utc), "Fake early sale");

        var clock = new FakeClock(zone: TimeZoneInfo.FindSystemTimeZoneById("America/Chicago"));
        var maps = new NoTaxMaps();
        var useCase = new BuildReport(store, new FakeImportStore(), new NoSettings(), maps, new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), maps), new FakePaperStore(),
            clock: clock);

        var report = await useCase.HandleAsync(new ReportQuery(ReportKind.GeneralLedger, 2026));

        Assert.Contains(report.Report.Rows, r => r[1] == "2026-12-31 23:30");
        Assert.Contains(report.Report.Rows, r => r[1] == "2027-01-01 00:30");
    }

    private static async Task PostAsync(InMemoryLedgerStore store, Period period, Account debit, Account credit, DateTime postedAt, string memo)
    {
        var entry = JournalEntry.CreateDraft(new DateOnly(2026, 12, 31), memo, period,
            new List<Posting> { Posting.Create(debit.Id, 10m, memo), Posting.Create(credit.Id, -10m, memo) }, Now);
        entry.Post(period, postedAt);
        await store.AddEntryAsync(entry);
    }

    private sealed class NoSettings : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(null);
    }

    private sealed class NoTaxMaps : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => throw new NotSupportedException("not used by the general ledger");
        public int LatestYear(string chart) => 2026;
        public IReadOnlyList<int> YearsFor(string chart) => new[] { 2026 };
        public decimal Form1099Threshold(int taxYear) => 600m;
        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 600m;
            sourceUrl = null;
            return true;
        }
    }
}
