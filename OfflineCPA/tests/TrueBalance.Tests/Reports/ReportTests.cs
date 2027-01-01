using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Application.Charts;
using ClosedXML.Excel;
using Application.Interfaces;
using Application.Reports;
using Application.Vendors;
using Backend.Endpoints;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Reporting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Vendors;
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
        => new(store, imports ?? new FakeImportStore(), new FakeSettingsStore(), new FakeTaxMapCatalog(), new MaskingPiiMasker(),
            new TrueBalance.Tests.Fakes.FakeMileageLogStore(), new TrueBalance.Tests.Fakes.FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), new FakeTaxMapCatalog()),
            new TrueBalance.Tests.Fakes.FakePaperStore());

    [Fact]
    public async Task Fixed_dataset_produces_known_totals_and_balances()
    {
        var (store, _) = FixedDataset();
        var useCase = UseCase(store);

        var tb = await useCase.HandleAsync(new ReportQuery(ReportKind.TrialBalance, Year));
        Assert.EndsWith(", cash basis", tb.Report.PeriodLabel);
        Assert.Equal("cash", tb.Basis);
        var totalRow = tb.Report.Rows[^1];
        Assert.Equal("650.00", totalRow[3]);
        Assert.Equal("650.00", totalRow[4]);

        var pl = await useCase.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, Year));
        Assert.Contains(pl.Report.Rows, r => r[2] == "Total revenue" && r[3] == "500.00");
        Assert.Contains(pl.Report.Rows, r => r[2] == "Total expenses" && r[3] == "100.00");
        Assert.Contains(pl.Report.Rows, r => r[2] == "Net income" && r[3] == "400.00");

        var bs = await useCase.HandleAsync(new ReportQuery(ReportKind.BalanceSheet, Year));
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

        var tax = await useCase.HandleAsync(new ReportQuery(ReportKind.TaxLineSummary, Year));
        var pl = await useCase.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, Year));

        var taxTotal = Assert.Single(tax.Report.Rows, r => r[1] == "Total expenses (tax lines only, deductible share)")[2];
        var expenseTotal = Assert.Single(pl.Report.Rows, r => r[2] == "Total expenses")[3];
        Assert.Equal(expenseTotal, taxTotal);
        // A revenue account with no tax line is named apart, so the tax-line totals never pass for the profit and loss.
        Assert.Equal("0.00", Assert.Single(tax.Report.Rows, r => r[1] == "Total income (tax lines only)")[2]);
        Assert.Equal("500.00", Assert.Single(tax.Report.Rows, r => r[1] == "Income not on a tax line")[2]);
        Assert.Contains(tax.Report.Rows, r => r[0] == "1120S-20" && r[1].Contains("Line 20"));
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

        var result = await useCase.HandleAsync(new ReportQuery(ReportKind.TrialBalance, Year));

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

        Assert.Equal("A,B", CsvLines(csv)[0]);
        Assert.Contains("\"say \"\"hi\"\", ok\"", csv);
    }

    private static string[] CsvLines(string csv) =>
        csv.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("+1+1", "'+1+1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\t=1+1", "'\t=1+1")]
    [InlineData("\r=1+1", "\"'\r=1+1\"")]
    public async Task Csv_export_prefixes_formula_leading_characters_with_a_single_quote(string cell, string expectedLine)
    {
        var exporter = new ReportFileExporter();
        var report = new ReportData("demo", "Demo", "2026", new[] { "C" },
            new IReadOnlyList<string>[] { new[] { cell } });

        var csv = Encoding.UTF8.GetString(await exporter.ExportCsvAsync(report));

        Assert.Contains(expectedLine, CsvLines(csv));
    }

    [Theory]
    [InlineData("-12.50")]
    [InlineData("0.00")]
    [InlineData("+5.25")]
    public async Task Csv_export_leaves_plain_numbers_unchanged(string cell)
    {
        var exporter = new ReportFileExporter();
        var report = new ReportData("demo", "Demo", "2026", new[] { "C" },
            new IReadOnlyList<string>[] { new[] { cell } });

        var csv = Encoding.UTF8.GetString(await exporter.ExportCsvAsync(report));

        Assert.Contains(cell, CsvLines(csv));
    }

    [Fact]
    public async Task The_vendor_1099_summary_report_shows_tax_ids_as_last_four_only()
    {
        var (store, period) = FixedDataset();
        var entry = JournalEntry.CreateDraft(new DateOnly(Year, 6, 15), "Fake Vendor 1 purchase", period,
            Lines((ExpenseAcct("5000", "Fake Expense", "1120S-20"), 2500m), (Asset("1000", "Fake Checking"), -2500m)), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);

        var vendors = new FakeVendorStore();
        var vendor = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 1", Issue1099 = true, TaxIdKind = "ein", TaxIdLastFour = "4821" };
        vendors.Vendors.Add(vendor);
        var payments = new FakeVendorPaymentStore();
        await payments.AddAsync(VendorPayment.Create(vendor.Id, entry.Id, PaidBy.BankOrCash, Now));

        var useCase = new BuildReport(store, new FakeImportStore(), new FakeSettingsStore(), new FakeTaxMapCatalog(),
            new MaskingPiiMasker(), new TrueBalance.Tests.Fakes.FakeMileageLogStore(), new TrueBalance.Tests.Fakes.FakeExpenseStore(),
            new Get1099Summary(vendors, store, payments, new FakeTaxMapCatalog()), new TrueBalance.Tests.Fakes.FakePaperStore());

        var result = await useCase.HandleAsync(new ReportQuery(ReportKind.Vendor1099Summary, Year));

        Assert.Equal("vendor-1099-summary", result.Report.Name);
        Assert.Equal(new[] { "Vendor", "Tax ID", $"Paid in {Year}", "Paid by card", "1099" }, result.Report.Columns);
        var row = Assert.Single(result.Report.Rows);
        Assert.Equal("Fake Vendor 1", row[0]);
        Assert.Equal("EIN ••-•••4821", row[1]);
        Assert.Equal("2500.00", row[2]);
        Assert.Equal("0.00", row[3]);
        Assert.Equal("Needs a 1099", row[4]);
        var csv = Encoding.UTF8.GetString(await new ReportFileExporter().ExportCsvAsync(result.Report));
        Assert.Contains("4821", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("123456789", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("12-3456789", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Xlsx_export_writes_a_formula_like_cell_as_text_with_no_formula()
    {
        var exporter = new ReportFileExporter();
        var report = new ReportData("demo", "Demo", "2026", new[] { "C" },
            new IReadOnlyList<string>[] { new[] { "=1+1" } });

        var bytes = await exporter.ExportXlsxAsync(report);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var cell = workbook.Worksheets.First().Cell(5, 1); // header row is 4, first data row is 5
        Assert.Equal("=1+1", cell.GetString());
        Assert.False(cell.HasFormula);
    }

    [Fact]
    public async Task The_general_ledger_csv_from_the_route_never_starts_the_memo_with_a_formula_character()
    {
        await using var app = await ReportHostAsync("=HYPERLINK(\"http://example.invalid\",\"click\")");
        var client = app.GetTestClient();

        var csv = await ReadExportAsync(client, $"/api/reports/general-ledger?year={Year}&format=csv");
        var memoLines = CsvLines(csv).Where(l => l.Contains("HYPERLINK")).ToList();
        Assert.NotEmpty(memoLines);
        foreach (var line in memoLines)
        {
            Assert.Contains("'=HYPERLINK", line);
        }
    }

    [Fact]
    public async Task The_general_ledger_keeps_the_reference_column_and_fills_it_from_the_entry()
    {
        var period = YearPeriod();
        var cash = Asset("1000", "Fake Cash");
        var income = RevenueAcct("4000", "Fake Revenue");
        var store = StoreWith(period, new[] { cash, income });
        var withRef = JournalEntry.CreateDraft(new DateOnly(Year, 3, 1), "Sale", period,
            new[] { Posting.Create(cash.Id, 10m, "Sale"), Posting.Create(income.Id, -10m, "Sale") }, Now, "INV-0042");
        withRef.Post(period, Now);
        var noRef = JournalEntry.CreateDraft(new DateOnly(Year, 3, 2), "Cash sale", period,
            new[] { Posting.Create(cash.Id, 5m, "Cash sale"), Posting.Create(income.Id, -5m, "Cash sale") }, Now);
        noRef.Post(period, Now);
        await store.AddEntryAsync(withRef);
        await store.AddEntryAsync(noRef);

        var result = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.GeneralLedger, Year));

        var last = result.Report.Columns.ToList().IndexOf("Reference");
        Assert.Equal(8, last);
        var refs = result.Report.Rows.Select(r => r[last]).ToList();
        Assert.Equal(2, refs.Count(r => r == "INV-0042"));
        Assert.Equal(2, refs.Count(r => r.Length == 0));
    }

    [Fact]
    public async Task The_ledger_shows_journal_numbers_and_the_balance_sheet_says_as_of()
    {
        // BG-162: a short number instead of a 36-character id, and a reversal gets one of its own.
        var (store, _) = FixedDataset("Cash sale");
        var use = UseCase(store);

        var gl = (await use.HandleAsync(new ReportQuery(ReportKind.GeneralLedger, Year))).Report;
        var sheet = (await use.HandleAsync(new ReportQuery(ReportKind.BalanceSheet, Year))).Report;

        Assert.All(gl.Rows, r => Assert.Matches("^JE-[0-9]+$", r[2]));
        Assert.All(gl.Rows.Where(r => r[10].Length > 0), r => Assert.NotEqual(r[2], r[10]));
        Assert.StartsWith($"As of {Year}-12-31", sheet.PeriodLabel);
    }

    private static readonly string PiiMemo =
        $"Fake Vendor invoice, SSN {FakePii.SsnFormatted}, account {FakePii.AccountNumberA}";

    private static async Task<WebApplication> ReportHostAsync(string memo)
    {
        var (store, _) = FixedDataset(memo);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IClock>(new TrueBalance.Tests.Ledger.FakeClock());
        builder.Services.AddSingleton<ILedgerStore>(store);
        builder.Services.AddSingleton<IImportStore>(new FakeImportStore());
        builder.Services.AddSingleton<IBookSettingsStore>(new FakeSettingsStore());
        builder.Services.AddSingleton<ITaxMapCatalog>(new FakeTaxMapCatalog());
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        builder.Services.AddSingleton<IMileageLogStore>(new TrueBalance.Tests.Fakes.FakeMileageLogStore());
        builder.Services.AddSingleton<IExpenseStore>(new TrueBalance.Tests.Fakes.FakeExpenseStore());
        builder.Services.AddSingleton<Application.Vendors.IVendorStore>(new FakeVendorStore());
        builder.Services.AddSingleton<Application.Vendors.IVendorPaymentStore>(new FakeVendorPaymentStore());
        builder.Services.AddSingleton<IReportExporter>(new ReportFileExporter());
        builder.Services.AddScoped<ICpaPacketExporter, CpaPacketExporter>();
        builder.Services.AddSingleton<IExportFileWriter>(
            new TrueBalance.Tests.Fakes.FakeExportFileWriter(Path.Combine(Path.GetTempPath(), "tb-report-tests", Guid.NewGuid().ToString("N"))));
        builder.Services.AddDbContext<OfflineCPADbContext>(o => o.UseInMemoryDatabase("report-tests-" + Guid.NewGuid()));
        builder.Services.AddScoped<Application.Papers.Ports.IPaperStore, Infrastructure.Papers.Templates.EfPaperStore>();
        // Only the module registers BuildReport; the host adds nothing for it.
        new ReportEndpoints().AddServices(builder.Services);
        var app = builder.Build();
        new ReportEndpoints().Map(app);
        await app.StartAsync();
        return app;
    }

    private static void AssertNoFakePii(string text)
    {
        Assert.DoesNotContain(FakePii.SsnFormatted, text);
        Assert.DoesNotContain(FakePii.SsnBare, text);
        Assert.DoesNotContain(FakePii.AccountNumberA, text);
    }

    /// <summary>
    /// BG-149: the export route writes the file to disk and returns { savedTo, fileName }.
    /// This helper calls the route, reads the file back, and returns its text.
    /// </summary>
    private static async Task<string> ReadExportAsync(HttpClient client, string route)
    {
        var response = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var savedTo = doc.RootElement.GetProperty("savedTo").GetString();
        Assert.False(string.IsNullOrWhiteSpace(savedTo), "Export response carried no savedTo path.");
        Assert.True(File.Exists(savedTo), $"Export file not on disk: {savedTo}");
        return await File.ReadAllTextAsync(savedTo);
    }

    private static string AllText(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        var text = new StringBuilder();
        foreach (var entry in archive.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            text.AppendLine(reader.ReadToEnd());
        }
        return text.ToString();
    }

    [Theory]
    [InlineData("trial-balance")]
    [InlineData("profit-and-loss")]
    [InlineData("balance-sheet")]
    [InlineData("general-ledger")]
    [InlineData("tax-lines")]
    [InlineData("receipts-index")]
    [InlineData("mileage-log")]
    [InlineData("expense-list")]
    public async Task Every_report_masks_a_memo_even_when_the_old_full_tin_switch_is_sent(string name)
    {
        await using var app = await ReportHostAsync(PiiMemo);
        var client = app.GetTestClient();

        foreach (var query in new[] { "", "&includeFullTin=true" })
        {
            var csv = await ReadExportAsync(client, $"/api/reports/{name}?year={Year}&format=csv{query}");
            AssertNoFakePii(csv);
        }
    }

    [Fact]
    public async Task The_1099_summary_is_not_a_report_and_returns_400()
    {
        await using var app = await ReportHostAsync("Fake Vendor 1 purchase");

        var response = await app.GetTestClient().GetAsync($"/api/reports/1099-summary?year={Year}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_cpa_packet_lists_its_reports_and_chart_of_accounts_including_the_1099_summary_the_reconciliation_and_no_raw_pii()
    {
        await using var app = await ReportHostAsync(PiiMemo);

        // An old client may still send includeFullTin; it must change nothing.
        var response = await app.GetTestClient().PostAsJsonAsync(
            "/api/exports/cpa-packet", new { taxYear = Year, includeFullTin = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var savedTo = doc.RootElement.GetProperty("savedTo").GetString();
        Assert.True(File.Exists(savedTo), $"CPA packet not on disk: {savedTo}");
        var bytes = await File.ReadAllBytesAsync(savedTo);
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var expected = new[]
            {
                "trial-balance", "profit-and-loss", "balance-sheet", "general-ledger", "tax-lines", "receipts-index",
                "mileage-log", "expense-list", "vendor-1099-summary", "event-log", "cash-flow", "reconciliation", "chart-of-accounts"
            }
            .SelectMany(n => new[] { $"{n}.csv", $"{n}.xlsx" })
            .Append("README.txt")
            .Order(StringComparer.Ordinal);
        Assert.Equal(expected, archive.Entries.Select(e => e.Name).Order(StringComparer.Ordinal));

        foreach (var entry in archive.Entries)
        {
            using var stream = new MemoryStream();
            await using (var source = entry.Open()) await source.CopyToAsync(stream);
            AssertNoFakePii(entry.Name.EndsWith(".xlsx") ? AllText(stream.ToArray()) : Encoding.UTF8.GetString(stream.ToArray()));
        }

        using var readme = new StreamReader(archive.GetEntry("README.txt")!.Open());
        var readmeText = await readme.ReadToEndAsync();
        Assert.Contains("masked", readmeText);
        Assert.Contains("Recordkeeping basis: cash.", readmeText);
        Assert.Contains("Recordkeeping support only. This is not a tax return and not tax advice or legal advice.", readmeText, StringComparison.Ordinal);
        Assert.DoesNotContain("opts in", readmeText);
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
            new List<string> { "1120S-20" },
            new HashSet<string> { "1120S-20" },
            new Dictionary<string, string> { ["5000"] = "1120S-20" },
            new Dictionary<string, string> { ["1120S-20"] = "Line 20: Other deductions (travel and meals go here)" });

        public TaxMap Find(string chart, int taxYear) => Map;

        public int LatestYear(string chart) => Year;

        public IReadOnlyList<int> YearsFor(string chart) => [Year];

        public decimal Form1099Threshold(int taxYear) => 2000m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 2000m;
            sourceUrl = "https://www.irs.gov/pub/irs-pdf/i1099mec.pdf";
            return taxYear == Year;
        }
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
        public Task<CsvMappingProfile?> FindProfileAsync(string bankName, Domain.Enums.PaperFormat format = Domain.Enums.PaperFormat.Csv, CancellationToken ct = default) => Task.FromResult<CsvMappingProfile?>(null);
        public Task AddProfileAsync(CsvMappingProfile profile, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }
}
