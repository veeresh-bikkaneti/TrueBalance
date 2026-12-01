using System.IO.Compression;
using System.Text;
using Application.Charts;
using Application.Interfaces;
using Application.Reports;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Reporting;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reports;

public class ReportTests
{
    private const int Year = 2026;

    private static Account Asset(string code, string name) => new() { Code = code, Name = name, Type = AccountType.Asset };
    private static Account Liability(string code, string name) => new() { Code = code, Name = name, Type = AccountType.Liability };
    private static Account EquityAcct(string code, string name) => new() { Code = code, Name = name, Type = AccountType.Equity };
    private static Account RevenueAcct(string code, string name) => new() { Code = code, Name = name, Type = AccountType.Revenue };
    private static Account ExpenseAcct(string code, string name, string taxLineId) =>
        new() { Code = code, Name = name, Type = AccountType.Expense, TaxLineId = taxLineId };

    /// <summary>
    /// Fixed fake dataset: Checking 550, Payable 150, Revenue 500, Expense 100, Equity 0.
    /// Trial balance debits 650 = credits 650; assets 550 = liabilities 150 + equity 400.
    /// </summary>
    private static (InMemoryLedgerStore Store, Period Period) FixedDataset(string vendorMemo = "Fake Vendor 1 purchase")
    {
        var period = YearPeriod();
        var checking = Asset("1000", "Fake Checking");
        var payable = Liability("2000", "Fake Payable");
        var equity = EquityAcct("3000", "Fake Equity");
        var revenue = RevenueAcct("4000", "Fake Revenue");
        var expense = ExpenseAcct("5000", "Fake Expense", "1120S-20");
        var store = StoreWith(period, new[] { checking, payable, equity, revenue, expense });

        void Post(params (Account account, decimal amount)[] lines)
        {
            var entry = JournalEntry.CreateDraft(new DateOnly(Year, 6, 15), vendorMemo, period,
                lines.Select(l => Posting.Create(l.account.Id, l.amount, vendorMemo)).ToList(), Now);
            entry.Post(period, Now);
            store.AddEntryAsync(entry).Wait();
        }

        Post((expense, 100m), (checking, -100m));
        Post((checking, 500m), (revenue, -500m));
        Post((checking, 200m), (payable, -200m));
        Post((payable, 50m), (checking, -50m));
        return (store, period);
    }

    private static BuildReport UseCase(InMemoryLedgerStore store, FakeImportStore? imports = null)
        => new(store, imports ?? new FakeImportStore(), new FakeSettingsStore(), new FakeTaxMapCatalog(), new MaskingPiiMasker());

    [Fact]
    public async Task Fixed_dataset_produces_known_totals_and_balances()
    {
        var (store, _) = FixedDataset();
        var useCase = UseCase(store);

        var tb = await useCase.HandleAsync(new ReportQuery(ReportKind.TrialBalance, Year, false));
        var totalRow = tb.Report.Rows[^1];
        Assert.Equal("650.00", totalRow[3]);
        Assert.Equal("650.00", totalRow[4]);

        var pl = await useCase.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, Year, false));
        Assert.Contains(pl.Report.Rows, r => r[2] == "Total revenue" && r[3] == "500.00");
        Assert.Contains(pl.Report.Rows, r => r[2] == "Total expenses" && r[3] == "100.00");
        Assert.Contains(pl.Report.Rows, r => r[2] == "Net income" && r[3] == "400.00");

        var bs = await useCase.HandleAsync(new ReportQuery(ReportKind.BalanceSheet, Year, false));
        var assets = Assert.Single(bs.Report.Rows, r => r[2] == "Total assets");
        var liabilities = Assert.Single(bs.Report.Rows, r => r[2] == "Total liabilities");
        var equityTotal = Assert.Single(bs.Report.Rows, r => r[2] == "Total equity");
        Assert.Equal("550.00", assets[3]);
        Assert.Equal("150.00", liabilities[3]);
        Assert.Equal("400.00", equityTotal[3]);
        var sum = decimal.Parse(liabilities[3], System.Globalization.CultureInfo.InvariantCulture)
                  + decimal.Parse(equityTotal[3], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(assets[3], sum.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Tax_line_summary_total_equals_the_pl_expense_total()
    {
        var (store, _) = FixedDataset();
        var useCase = UseCase(store);

        var tax = await useCase.HandleAsync(new ReportQuery(ReportKind.TaxLineSummary, Year, false));
        var pl = await useCase.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, Year, false));

        var taxTotal = tax.Report.Rows[^1][2];
        var expenseTotal = Assert.Single(pl.Report.Rows, r => r[2] == "Total expenses")[3];
        Assert.Equal(expenseTotal, taxTotal);
        Assert.Contains(tax.Report.Rows, r => r[0] == "1120S-20" && r[1].Contains("Line 20"));
    }

    [Fact]
    public async Task Reports_mask_pii_by_default_and_keep_full_values_only_when_opted_in()
    {
        var (store, _) = FixedDataset($"Fake Vendor invoice, SSN {FakePii.SsnFormatted}");
        var useCase = UseCase(store);

        var masked = await useCase.HandleAsync(new ReportQuery(ReportKind.GeneralLedger, Year, IncludeFullTin: false));
        var maskedText = string.Join('\n', masked.Report.Rows.Select(r => string.Join('|', r)));
        Assert.DoesNotContain(FakePii.SsnFormatted, maskedText);
        Assert.DoesNotContain(FakePii.SsnBare, maskedText);

        var full = await useCase.HandleAsync(new ReportQuery(ReportKind.GeneralLedger, Year, IncludeFullTin: true));
        var fullText = string.Join('\n', full.Report.Rows.Select(r => string.Join('|', r)));
        Assert.Contains(FakePii.SsnFormatted, fullText);
    }

    [Fact]
    public async Task Cpa_packet_zip_contains_no_raw_pii_unless_opted_in()
    {
        var (store, _) = FixedDataset($"Fake Vendor invoice, SSN {FakePii.SsnFormatted}");
        var useCase = UseCase(store);
        var packet = new CpaPacketExporter(useCase, new ReportFileExporter());

        var zipBytes = await packet.BuildPacketAsync(Year, includeFullTin: false);
        using var archive = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read);
        var names = archive.Entries.Select(e => e.Name).ToList();
        Assert.Contains("README.txt", names);
        Assert.Contains("trial-balance.csv", names);
        Assert.Contains("general-ledger.xlsx", names);

        var gl = archive.GetEntry("general-ledger.csv")!;
        using var reader = new StreamReader(gl.Open());
        var csv = await reader.ReadToEndAsync();
        Assert.DoesNotContain(FakePii.SsnFormatted, csv);

        var readme = archive.GetEntry("README.txt")!;
        using var readmeReader = new StreamReader(readme.Open());
        Assert.Contains("masked by default", await readmeReader.ReadToEndAsync());
    }

    [Fact]
    public async Task Unposted_staged_rows_and_unreconciled_accounts_raise_warnings()
    {
        var (store, _) = FixedDataset();
        var imports = new FakeImportStore();
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", Now);
        batch.MarkStaged();
        imports.AddBatch(batch);
        imports.AddRow(batch.Id, StagedRowStatus.Pending);
        imports.AddRow(batch.Id, StagedRowStatus.Posted);
        var useCase = UseCase(store, imports);

        var result = await useCase.HandleAsync(new ReportQuery(ReportKind.TrialBalance, Year, false));

        Assert.Contains(result.Warnings, w => w.Contains("1 staged statement row(s)"));
        Assert.Contains(result.Warnings, w => w.Contains("not reconciled"));
        Assert.DoesNotContain(result.Warnings, w => w.Contains("does not balance"));
    }

    [Fact]
    public async Task Csv_export_quotes_cells_with_commas_and_doubles_quotes()
    {
        var exporter = new ReportFileExporter();
        var report = new ReportData("demo", "Demo, title", "2026", new[] { "A", "B" },
            new IReadOnlyList<string>[] { new[] { "plain", "say \"hi\", ok" } });

        var csv = Encoding.UTF8.GetString(await exporter.ExportCsvAsync(report));

        Assert.Contains("\"Demo, title\"", csv);
        Assert.Contains("\"say \"\"hi\"\", ok\"", csv);
    }

    private sealed class FakeSettingsStore : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = Year });
    }

    private sealed class FakeTaxMapCatalog : ITaxMapCatalog
    {
        private static readonly TaxMap Map = new(
            "s-corporation",
            Year,
            new HashSet<string> { "1120S-20" },
            new Dictionary<string, string> { ["5000"] = "1120S-20" },
            new Dictionary<string, string> { ["1120S-20"] = "Line 20: Other deductions (travel and meals go here)" });

        public TaxMap Find(string chart, int taxYear) => Map;

        public int LatestYear(string chart) => Year;

        public decimal Form1099Threshold(int taxYear) => 2000m;
    }

    private sealed class FakeImportStore : IImportStore
    {
        private readonly List<ImportBatch> _batches = new();
        private readonly Dictionary<Guid, List<StagedRow>> _rows = new();

        public void AddBatch(ImportBatch batch)
        {
            _batches.Add(batch);
            _rows[batch.Id] = new List<StagedRow>();
        }

        public void AddRow(Guid batchId, StagedRowStatus status)
        {
            var row = StagedRow.Stage(_batches.First(b => b.Id == batchId), Guid.NewGuid(), 1,
                new DateOnly(Year, 6, 15), "Fake row", 10m, null, false);
            if (status == StagedRowStatus.Posted) row.MarkPosted(Guid.NewGuid(), Guid.NewGuid(), Now);
            else if (status == StagedRowStatus.Duplicate) row.FlagDuplicate();
            _rows[batchId].Add(row);
        }

        public Task AddBatchAsync(ImportBatch batch, CancellationToken ct = default) { AddBatch(batch); return Task.CompletedTask; }
        public Task<ImportBatch?> FindBatchAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(_batches.FirstOrDefault(b => b.Id == id));
        public Task<IReadOnlyList<ImportBatch>> GetBatchesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<ImportBatch>>(_batches.ToList());
        public Task AddRowsAsync(IEnumerable<StagedRow> rows, CancellationToken ct = default) => Task.CompletedTask;
        public Task<StagedRow?> FindRowAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(_rows.Values.SelectMany(r => r).FirstOrDefault(r => r.Id == id));
        public Task<IReadOnlyList<StagedRow>> GetRowsAsync(Guid batchId, CancellationToken ct = default, bool includeDiscarded = false)
            => Task.FromResult<IReadOnlyList<StagedRow>>(_rows.TryGetValue(batchId, out var rows) ? rows.ToList() : []);
        public Task<IReadOnlyList<StagedRow>> GetAccountRowsAsync(Guid bankAccountId, DateOnly from, DateOnly to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<StagedRow>>([]);
        public Task<Guid?> LastPostedCategoryAsync(string matchKey, CancellationToken ct = default) => Task.FromResult<Guid?>(null);
        public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(true);
        public Task<AccountType?> FindAccountTypeAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult<AccountType?>(null);
        public Task<CsvMappingProfile?> FindProfileAsync(string bankName, CancellationToken ct = default) => Task.FromResult<CsvMappingProfile?>(null);
        public Task AddProfileAsync(CsvMappingProfile profile, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }
}
