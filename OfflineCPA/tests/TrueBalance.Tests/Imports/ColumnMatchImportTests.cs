using Application.Imports;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Infrastructure.Papers.Readers;
using Infrastructure.Services;
using Infrastructure.Vendors;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Papers.Readers;
using TrueBalance.Tests.Pii;
using static TrueBalance.Tests.Imports.ImportFlowTests;

namespace TrueBalance.Tests.Imports;

/// <summary>
/// TD-183: the import reads the columns the preview matched (same matcher), a CSV layout never applies to a PDF,
/// and a Word or HTML file with two or more tables reads the table the person picked. Synthetic data only.
/// </summary>
public sealed class ColumnMatchImportTests : IDisposable
{
    private const string Bank = "Fake Bank 1";

    // Opening 100.00: the balances step 95.50 -> 105.50, so the check passes.
    private const string TransactionCsv =
        "Transaction Date,Description,Amount,Running Balance\n"
        + "2026-01-02,COFFEE,-4.50,95.50\n"
        + "2026-01-03,PAY,10.00,105.50\n";

    private const string ReferenceCsv =
        "Transaction Date,Description,Amount,Running Balance,Reference\n"
        + "2026-01-02,COFFEE,-4.50,95.50,R-1\n"
        + "2026-01-03,PAY,10.00,105.50,R-2\n";

    private static readonly (double X, double Y, string Text)[] TransactionPage =
    {
        (40, 700, "Transaction Date"), (200, 700, "Description"), (350, 700, "Amount"), (480, 700, "Running Balance"),
        (40, 686, "2026-01-02"), (200, 686, "COFFEE"), (350, 686, "-4.50"), (480, 686, "95.50"),
        (40, 672, "2026-01-03"), (200, 672, "PAY"), (350, 672, "10.00"), (480, 672, "105.50"),
    };

    private const string TwoTableHtml =
        "<html><body>"
        + "<table><tr><th>Date</th><th>Description</th><th>Amount</th></tr>"
        + "<tr><td>2026-01-02</td><td>COFFEE</td><td>-4.50</td></tr></table>"
        // Different headers: the reader joins tables that share headers (a page-break continuation).
        + "<table><tr><th>Posted</th><th>Payee</th><th>Amount</th></tr>"
        + "<tr><td>2026-01-05</td><td>BOOKS</td><td>-12.99</td></tr>"
        + "<tr><td>2026-01-06</td><td>GAS</td><td>-31.10</td></tr></table>"
        + "</body></html>";

    private readonly string _path = Path.Combine(AppContext.BaseDirectory, $"tb-{Guid.NewGuid():N}.bin");
    private readonly string _db = Guid.NewGuid().ToString("N");
    private readonly Account _bank = LedgerTestData.Checking();

    public ColumnMatchImportTests()
    {
        using var db = NewDb();
        db.AddRange(_bank, LedgerTestData.YearPeriod());
        db.SaveChanges();
    }

    public void Dispose() => File.Delete(_path);

    private OfflineCPADbContext NewDb()
        => new(new DbContextOptionsBuilder<OfflineCPADbContext>().UseInMemoryDatabase(_db).Options);

    private static readonly ConfirmedLayout Signed = new(AmountLayout.Signed);

    private async Task<Guid> QueueAsync(OfflineCPADbContext db, byte[] content, string extension)
    {
        await File.WriteAllBytesAsync(_path, content);
        return await new QueueImport(new EfImportStore(db), new SystemClock()).HandleAsync(Guid.NewGuid(), extension);
    }

    private ImportStatement Csv(OfflineCPADbContext db) => new(new EfImportStore(db), new PathVault(_path),
        new IStatementImporter[] { new ReaderStatementImporter(new CsvPaperReader(), ".csv") }, new MaskingPiiMasker());

    private ImportStatement Pdf(OfflineCPADbContext db) => new(new EfImportStore(db), new PathVault(_path),
        new IStatementImporter[] { new ReaderStatementImporter(new PdfPaperReader(), ".pdf") }, new MaskingPiiMasker());

    private ImportStatement Html(OfflineCPADbContext db) => new(new EfImportStore(db), new PathVault(_path),
        new IStatementImporter[] { new ReaderStatementImporter(new HtmlPaperReader(), ".html") }, new MaskingPiiMasker());

    private async Task<List<StagedRow>> StagedAsync(OfflineCPADbContext db)
        => (await new EfImportStore(db).GetAccountRowsAsync(_bank.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).ToList();

    private ImportStatement Docx(OfflineCPADbContext db) => new(new EfImportStore(db), new PathVault(_path),
        new IStatementImporter[] { new ReaderStatementImporter(new DocxPaperReader(), ".docx") }, new MaskingPiiMasker());

    private Task<CsvLayoutPreview> PreviewAsync(OfflineCPADbContext db, Guid batchId, string? bankName, int? tableIndex = null)
        => new PreviewCsvLayout(new EfImportStore(db), new PathVault(_path),
            new IStatementImporter[]
            {
                new ReaderStatementImporter(new CsvPaperReader(), ".csv"),
                new ReaderStatementImporter(new PdfPaperReader(), ".pdf"),
                new ReaderStatementImporter(new HtmlPaperReader(), ".html"),
                new ReaderStatementImporter(new DocxPaperReader(), ".docx"),
            }, new MaskingPiiMasker()).HandleAsync(batchId, bankName, null, tableIndex);

    // Synthetic Word file: two tables, the second with different headers (not a page-break continuation).
    private static byte[] TwoTableDocx() => FakeDocx.WithBody(
        FakeDocx.Table(new[] { "Date", "Description", "Amount" }, new[] { "2026-01-02", "COFFEE", "-4.50" })
        + FakeDocx.Table(new[] { "Posted", "Payee", "Amount" }, new[] { "2026-01-05", "BOOKS", "-12.99" },
            new[] { "2026-01-06", "GAS", "-31.10" }));

    [Fact]
    public async Task Csv_with_transaction_date_and_running_balance_imports_without_a_saved_profile()
    {
        using var db = NewDb();
        var batch = await QueueAsync(db, System.Text.Encoding.UTF8.GetBytes(TransactionCsv), ".csv");

        var preview = await PreviewAsync(db, batch, Bank);
        Assert.Contains(preview.Columns, c => c.Header == "Transaction Date" && c.Role == "date");
        Assert.Contains(preview.Columns, c => c.Header == "Running Balance" && c.Role == "balance");
        Assert.Empty(preview.NotImported);

        var staged = await Csv(db).HandleAsync(new ImportStatementCommand(batch, _bank.Id, Bank, Signed));
        Assert.Equal(2, staged);
        Assert.Equal(2, (await StagedAsync(db)).Count);
    }

    [Fact]
    public async Task Csv_column_the_import_does_not_use_is_named_on_the_preview()
    {
        using var db = NewDb();
        var batch = await QueueAsync(db, System.Text.Encoding.UTF8.GetBytes(ReferenceCsv), ".csv");

        var preview = await PreviewAsync(db, batch, Bank);

        Assert.Equal(new[] { "Reference" }, preview.NotImported);
        Assert.Contains(preview.Columns, c => c.Header == "Running Balance" && c.Role == "balance");
    }

    [Fact]
    public async Task Pdf_with_transaction_date_and_running_balance_imports_without_a_saved_profile()
    {
        using var db = NewDb();
        var batch = await QueueAsync(db, FakePdf.WithWords(TransactionPage), ".pdf");

        var staged = await Pdf(db).HandleAsync(new ImportStatementCommand(batch, _bank.Id, Bank, Signed));

        Assert.Equal(2, staged);
    }

    [Fact]
    public async Task A_layout_made_for_a_csv_file_is_refused_for_a_pdf_with_a_plain_sentence()
    {
        using var db = NewDb();
        var batch = await QueueAsync(db, FakePdf.WithWords(TransactionPage), ".pdf");
        var layout = Signed with { Format = PaperFormat.Csv };

        var exception = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            Pdf(db).HandleAsync(new ImportStatementCommand(batch, _bank.Id, Bank, layout)));

        Assert.Equal("That layout is for a CSV file, so it cannot be used for this PDF file. Confirm this file's layout.",
            exception.Message);
        Assert.Empty(await StagedAsync(db));
    }

    [Fact]
    public async Task A_saved_csv_profile_is_not_applied_to_a_pdf()
    {
        using var db = NewDb();
        var csvBatch = await QueueAsync(db, System.Text.Encoding.UTF8.GetBytes(TransactionCsv), ".csv");
        // The saved CSV layout names a header the PDF does not carry.
        await new SaveCsvProfile(new EfImportStore(db), new MaskingPiiMasker())
            .HandleAsync(Bank, new CsvColumnMap("Posted", "Details", "Amount", null, null, null, null));
        await db.SaveChangesAsync();
        Assert.NotNull(await new EfImportStore(db).FindProfileAsync(Bank));
        Assert.Null(await new EfImportStore(db).FindProfileAsync(Bank, PaperFormat.Pdf));

        var batch = await QueueAsync(db, FakePdf.WithWords(TransactionPage), ".pdf");
        var staged = await Pdf(db).HandleAsync(new ImportStatementCommand(batch, _bank.Id, Bank, Signed));

        Assert.Equal(2, staged);
        Assert.NotEqual(Guid.Empty, csvBatch);
    }

    [Fact]
    public async Task Two_table_html_shows_the_table_count_and_reads_the_first_table_by_default()
    {
        using var db = NewDb();
        var batch = await QueueAsync(db, System.Text.Encoding.UTF8.GetBytes(TwoTableHtml), ".html");

        var preview = await PreviewAsync(db, batch, null);
        Assert.Equal(2, preview.TableCount);
        Assert.Equal(0, preview.TableIndex);

        var staged = await Html(db).HandleAsync(new ImportStatementCommand(batch, _bank.Id, null, Signed));
        Assert.Equal(1, staged);
    }

    [Fact]
    public async Task Picking_the_second_table_stages_that_tables_rows()
    {
        using var db = NewDb();
        var batch = await QueueAsync(db, System.Text.Encoding.UTF8.GetBytes(TwoTableHtml), ".html");

        var preview = await PreviewAsync(db, batch, null, tableIndex: 1);
        Assert.Equal(1, preview.TableIndex);

        var staged = await Html(db).HandleAsync(new ImportStatementCommand(batch, _bank.Id, null,
            Signed with { TableIndex = 1 }));

        Assert.Equal(2, staged);
        Assert.Equal(new[] { -31.10m, -12.99m }, (await StagedAsync(db)).Select(r => r.Amount).OrderBy(a => a));
    }

    [Fact]
    public async Task Two_table_docx_shows_the_table_count_and_stages_only_the_picked_table()
    {
        using var db = NewDb();
        var batch = await QueueAsync(db, TwoTableDocx(), ".docx");

        var preview = await PreviewAsync(db, batch, null);
        Assert.Equal(2, preview.TableCount);
        Assert.Equal(0, preview.TableIndex);

        var picked = await PreviewAsync(db, batch, null, tableIndex: 1);
        Assert.Equal(1, picked.TableIndex);
        Assert.Contains(picked.Columns, c => c.Header == "Payee");

        var staged = await Docx(db).HandleAsync(new ImportStatementCommand(batch, _bank.Id, null,
            Signed with { TableIndex = 1 }));

        Assert.Equal(2, staged);
        Assert.Equal(new[] { -31.10m, -12.99m }, (await StagedAsync(db)).Select(r => r.Amount).OrderBy(a => a));
    }
}
