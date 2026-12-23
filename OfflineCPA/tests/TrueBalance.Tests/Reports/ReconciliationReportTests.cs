using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Application.Charts;
using Application.Interfaces;
using Application.Reconciliation;
using Application.Reports;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Reporting;
using TrueBalance.Tests.Contract;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Vendors;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-238 + BG-243: the reconciliation state is data, not roadmap copy. A finished
/// reconciliation (through the real use case, which writes the audit marker) clears the
/// "not reconciled" note and says so; an undo brings the note back; the CPA packet carries
/// a reconciliation report naming each reconciled account (through date, cleared lines,
/// statement ending balance, difference) and each asset/liability account not yet
/// reconciled; and the report route answers from fresh books.
/// </summary>
public sealed class ReconciliationReportTests : IDisposable
{
    private const int Year = 2026;
    private static readonly DateTime Now = new(Year, 6, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Day = new(Year, 6, 15);
    private static readonly DateOnly Through = new(Year, 12, 31);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-reconciliation-report",
        Guid.NewGuid().ToString("N"));

    public ReconciliationReportTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_finished_reconciliation_clears_the_note_and_the_reports_say_so()
    {
        var (store, period, checking, _, revenue, _) = BooksWithBalance();
        var entry = await PostAsync(store, period, (checking, 100m), (revenue, -100m));
        await FinishAsync(store, checking, entry, 100m);

        var result = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.TrialBalance, Year));

        Assert.DoesNotContain(result.Warnings, w => w.Contains("not reconciled"));
        Assert.Contains(result.Warnings,
            w => w.Contains("Every asset and liability account with a balance is reconciled to its statement."));
    }

    [Fact]
    public async Task An_undone_reconciliation_brings_the_note_back()
    {
        var (store, period, checking, _, revenue, _) = BooksWithBalance();
        var entry = await PostAsync(store, period, (checking, 100m), (revenue, -100m));
        var clock = new FakeClock();
        await FinishAsync(store, checking, entry, 100m, clock);
        // The undo happens later than the finish, as real events do; the newest marker wins.
        clock.Advance(TimeSpan.FromMinutes(1));
        await new ReconcileAccount(store, clock).UndoAsync(checking.Id, Through, "local");

        var result = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.TrialBalance, Year));

        Assert.Contains(result.Warnings,
            w => w.Contains("1 asset or liability account with a balance is not reconciled to a statement yet"));
        Assert.DoesNotContain(result.Warnings, w => w.Contains("reconciled to its statement"));
    }

    [Fact]
    public async Task An_account_with_a_balance_and_no_marker_keeps_the_note()
    {
        var (store, period, checking, _, revenue, _) = BooksWithBalance();
        await PostAsync(store, period, (checking, 100m), (revenue, -100m));

        var result = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.TrialBalance, Year));

        Assert.Contains(result.Warnings,
            w => w.Contains("1 asset or liability account with a balance is not reconciled to a statement yet"));
    }

    [Fact]
    public async Task The_packet_carries_a_reconciliation_report_naming_each_account()
    {
        var (store, period, checking, payable, revenue, expense) = BooksWithBalance();
        var entry = await PostAsync(store, period, (checking, 100m), (revenue, -100m));
        await PostAsync(store, period, (expense, 50m), (payable, -50m));
        await FinishAsync(store, checking, entry, 100m);

        var packet = new CpaPacketExporter(UseCase(store), new ReportFileExporter(), store);
        using var archive = new ZipArchive(new MemoryStream(await packet.BuildPacketAsync(Year)), ZipArchiveMode.Read);

        var reconciliation = archive.GetEntry("reconciliation.csv");
        Assert.NotNull(reconciliation);
        var csv = await ReadAsync(archive, "reconciliation.csv");
        // The reconciled account: code, through date, cleared line count, ending balance, difference.
        Assert.Contains("1000", csv);
        Assert.Contains("2026-12-31", csv);
        Assert.Contains("100.00", csv);
        Assert.Contains("0.00", csv);
        // The asset/liability account not yet reconciled is listed too.
        Assert.Contains("2000", csv);
        Assert.Contains("Not yet reconciled", csv);
        // The README lists the new files.
        var readme = await ReadAsync(archive, "README.txt");
        Assert.Contains("reconciliation.csv", readme);
        Assert.NotNull(archive.GetEntry("reconciliation.xlsx"));
    }

    [Fact]
    public async Task The_reconciliation_report_route_answers_from_fresh_books()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var response = await host.GetResponseAsync("/api/reports/reconciliation?year=2026&format=json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await TestHost.BodyAsync(response));
        var report = doc.RootElement.GetProperty("report");
        Assert.Equal("reconciliation", report.GetProperty("name").GetString());
        Assert.Contains(report.GetProperty("columns").EnumerateArray().Select(c => c.GetString()),
            c => c == "Reconciled through");
    }

    private static (InMemoryLedgerStore Store, Period Period, Account Checking, Account Payable, Account Revenue, Account Expense) BooksWithBalance()
    {
        var period = YearPeriod();
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var payable = new Account { Code = "2000", Name = "Fake Payable", Type = AccountType.Liability };
        var revenue = new Account { Code = "4000", Name = "Fake Revenue", Type = AccountType.Revenue };
        var expense = new Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense };
        var store = StoreWith(period, new[] { checking, payable, revenue, expense });
        return (store, period, checking, payable, revenue, expense);
    }

    private static async Task<JournalEntry> PostAsync(InMemoryLedgerStore store, Period period,
        params (Account Account, decimal Amount)[] lines)
    {
        var entry = JournalEntry.CreateDraft(Day, "Fake memo", period,
            lines.Select(l => Posting.Create(l.Account.Id, l.Amount, "Fake memo")).ToList(), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
        return entry;
    }

    private static async Task FinishAsync(InMemoryLedgerStore store, Account account, JournalEntry entry, decimal balance,
        FakeClock? clock = null)
        => await new ReconcileAccount(store, clock ?? new FakeClock()).HandleAsync(
            new ReconcileAccountCommand(account.Id, Through, balance, new[] { entry.Id }, "local"));

    private static BuildReport UseCase(InMemoryLedgerStore store)
    {
        var maps = new EmptyTaxMaps();
        return new BuildReport(store, new FakeImportStore(), new EmptySettings(), maps, new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), maps), new FakePaperStore());
    }

    private static async Task<string> ReadAsync(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name);
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry.Open());
        return await reader.ReadToEndAsync();
    }

    private sealed class EmptySettings : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = Year });
    }

    private sealed class EmptyTaxMaps : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) =>
            new(chart, taxYear, new List<string>(), new HashSet<string>(), new Dictionary<string, string>(), new Dictionary<string, string>());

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
