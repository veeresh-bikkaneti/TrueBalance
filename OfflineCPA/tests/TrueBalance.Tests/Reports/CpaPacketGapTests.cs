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

/// <summary>CPA packet gaps: uncategorized money, numeric spreadsheet cells, a table-only CSV, and a cover that is not a tax return.</summary>
public class CpaPacketGapTests
{
    private const int Year = 2026;
    private static readonly DateTime Now = new(Year, 6, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Day = new(Year, 6, 15);

    [Fact]
    public async Task Profit_and_loss_includes_uncategorized_income()
    {
        var (store, period, checking) = Books();
        var missing = Guid.NewGuid();
        await PostAsync(store, period, (checking.Id, 80m), (missing, -80m));

        var pl = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, Year));

        Assert.Contains(pl.Report.Rows, r => r[2] == "Uncategorized income" && r[3] == "80.00");
        Assert.Contains(pl.Report.Rows, r => r[2] == "Total revenue" && r[3] == "80.00");
        Assert.Contains(pl.Report.Rows, r => r[2] == "Net income" && r[3] == "80.00");

        var bs = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.BalanceSheet, Year));
        Assert.Equal("80.00", Cell(bs.Report, "Total assets"));
        Assert.Equal("80.00", Cell(bs.Report, "Net income (current year)"));
        Assert.Equal(Cell(bs.Report, "Total assets"), Cell(bs.Report, "Total liabilities and equity"));
    }

    [Fact]
    public async Task Balance_sheet_includes_uncategorized_assets()
    {
        var (store, period, _) = Books();
        var revenue = new Account { Code = "4000", Name = "Fake Revenue", Type = AccountType.Revenue };
        store.AddAccount(revenue);
        var missing = Guid.NewGuid();
        await PostAsync(store, period, (missing, 75m), (revenue.Id, -75m));

        var bs = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.BalanceSheet, Year));

        Assert.Contains(bs.Report.Rows, r => r[2] == "Uncategorized assets" && r[3] == "75.00");
        Assert.Equal("75.00", Cell(bs.Report, "Total assets"));
        Assert.Equal("75.00", Cell(bs.Report, "Net income (current year)"));
        Assert.Equal(Cell(bs.Report, "Total assets"), Cell(bs.Report, "Total liabilities and equity"));
    }

    [Fact]
    public async Task Xlsx_amount_cells_are_numbers_and_a_text_looking_account_code_stays_text()
    {
        var exporter = new ReportFileExporter();
        var report = new ReportData("demo", "Demo", "2026", new[] { "Code", "Account", "Amount", "Debit" },
            new IReadOnlyList<string>[] { new[] { "0100", "1000", "15.00", "-2.50" } });

        using var workbook = new XLWorkbook(new MemoryStream(await exporter.ExportXlsxAsync(report)));
        var sheet = workbook.Worksheets.First();
        var code = sheet.Cell(5, 1);
        var account = sheet.Cell(5, 2);
        var amount = sheet.Cell(5, 3);
        var debit = sheet.Cell(5, 4);

        Assert.Equal(XLDataType.Text, code.DataType);
        Assert.Equal("0100", code.GetString());
        Assert.Equal(XLDataType.Text, account.DataType);
        Assert.Equal("1000", account.GetString());
        Assert.Equal(XLDataType.Number, amount.DataType);
        Assert.Equal(15.00m, amount.GetValue<decimal>());
        Assert.Equal(XLDataType.Number, debit.DataType);
        Assert.Equal(-2.50m, debit.GetValue<decimal>());
        Assert.False(amount.HasFormula);
    }

    [Fact]
    public async Task Csv_download_is_the_table_only()
    {
        var exporter = new ReportFileExporter();
        var report = new ReportData(
            "profit-and-loss",
            "Profit and loss",
            "Tax year 2026 (recordkeeping support only; not tax or legal advice)",
            new[] { "Section", "Code", "Name", "Amount" },
            new IReadOnlyList<string>[] { new[] { "Revenue", "4000", "Fake Revenue", "80.00" } });

        var csv = Encoding.UTF8.GetString(await exporter.ExportCsvAsync(report));
        var lines = csv.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToArray();

        Assert.Equal("Section,Code,Name,Amount", lines[0]);
        Assert.Contains("Revenue,4000,Fake Revenue,80.00", lines);
        Assert.DoesNotContain("Profit and loss", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("recordkeeping support only", csv, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Packet_zip_includes_the_general_ledger_and_the_on_screen_profit_and_loss()
    {
        var (store, period, checking) = Books();
        var missing = Guid.NewGuid();
        await PostAsync(store, period, (checking.Id, 80m), (missing, -80m));
        var build = UseCase(store);
        var files = new ReportFileExporter();
        var packet = new CpaPacketExporter(build, files, store);

        var onScreenPl = (await build.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, Year))).Report;
        var onScreenGl = (await build.HandleAsync(new ReportQuery(ReportKind.GeneralLedger, Year))).Report;
        using var archive = new ZipArchive(new MemoryStream(await packet.BuildPacketAsync(Year)), ZipArchiveMode.Read);

        var pl = await ReadAsync(archive, "profit-and-loss.csv");
        var gl = await ReadAsync(archive, "general-ledger.csv");
        Assert.Equal(Encoding.UTF8.GetString(await files.ExportCsvAsync(onScreenPl)), pl);
        Assert.Equal(Encoding.UTF8.GetString(await files.ExportCsvAsync(onScreenGl)), gl);
        Assert.Contains("Uncategorized income", pl, StringComparison.Ordinal);
        Assert.Contains("80.00", pl, StringComparison.Ordinal);
        Assert.Contains("80.00", gl, StringComparison.Ordinal);
        Assert.DoesNotContain("placeholder", pl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("placeholder", gl, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Packet_cover_says_recordkeeping_support_only_not_a_tax_return_and_not_tax_advice()
    {
        var (store, _, _) = Books();
        var packet = new CpaPacketExporter(UseCase(store), new ReportFileExporter(), store);
        using var archive = new ZipArchive(new MemoryStream(await packet.BuildPacketAsync(Year)), ZipArchiveMode.Read);
        var cover = await ReadAsync(archive, "README.txt");

        Assert.Contains("recordkeeping support only", cover, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not a tax return", cover, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not tax advice", cover, StringComparison.OrdinalIgnoreCase);
    }

    private static string Cell(ReportData report, string name)
    {
        var row = Assert.Single(report.Rows, r => r.Count > 2 && r[2] == name);
        return row[3];
    }

    private static async Task<string> ReadAsync(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name);
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry.Open());
        return await reader.ReadToEndAsync();
    }

    private static (InMemoryLedgerStore Store, Period Period, Account Checking) Books()
    {
        var period = YearPeriod();
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var store = StoreWith(period, new[] { checking });
        return (store, period, checking);
    }

    private static async Task PostAsync(InMemoryLedgerStore store, Period period, params (Guid AccountId, decimal Amount)[] lines)
    {
        var entry = JournalEntry.CreateDraft(Day, "Fake memo", period,
            lines.Select(l => Posting.Create(l.AccountId, l.Amount)).ToList(), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
    }

    private static BuildReport UseCase(InMemoryLedgerStore store)
    {
        var maps = new EmptyTaxMaps();
        return new BuildReport(store, new FakeImportStore(), new EmptySettings(), maps, new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), maps), new FakePaperStore());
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
