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

/// <summary>A synthetic text-layer PDF goes through the same confirm step as a CSV and loses no row. Placeholder names only.</summary>
public sealed class PdfStatementImportTests : IDisposable
{
    private static readonly ConfirmedLayout Signed = new(AmountLayout.Signed);

    private static readonly (double X, double Y, string Text)[] HeadedPage =
    {
        (40, 700, "Date"), (200, 700, "Description"), (350, 700, "Amount"), (450, 700, "Balance"),
        (40, 686, "2026-01-02"), (200, 686, "COFFEE"), (350, 686, "-4.50"), (450, 686, "95.50"),
        (40, 672, "2026-01-03"), (200, 672, "PAY"), (350, 672, "10.00"), (450, 672, "105.50"),
    };

    private static readonly (double X, double Y, string Text)[] ContinuedPage =
    {
        (40, 700, "2026-01-04"), (200, 700, "GAS"), (350, 700, "-31.10"), (450, 700, "74.40"),
        (40, 686, "2026-01-05"), (200, 686, "BOOKS"), (350, 686, "-12.99"), (450, 686, "61.41"),
    };

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"tb-{Guid.NewGuid():N}.pdf");
    private readonly string _db = Guid.NewGuid().ToString("N");
    private readonly Account _bank = LedgerTestData.Checking();

    public PdfStatementImportTests()
    {
        using var db = NewDb();
        db.AddRange(_bank, LedgerTestData.YearPeriod());
        db.SaveChanges();
    }

    public void Dispose() => File.Delete(_path);

    private OfflineCPADbContext NewDb()
        => new(new DbContextOptionsBuilder<OfflineCPADbContext>().UseInMemoryDatabase(_db).Options);

    private async Task<int> ImportAsync(OfflineCPADbContext db, byte[] pdf, ConfirmedLayout? layout)
    {
        var store = new EfImportStore(db);
        var id = await new QueueImport(store, new SystemClock()).HandleAsync(Guid.NewGuid(), ".pdf");
        File.WriteAllBytes(_path, pdf);
        var useCase = new ImportStatement(store, new PathVault(_path),
            new IStatementImporter[] { new ReaderStatementImporter(new PdfPaperReader(), ".pdf") }, new MaskingPiiMasker());
        return await useCase.HandleAsync(new ImportStatementCommand(id, _bank.Id, "Fake Bank 1", layout));
    }

    private async Task<List<StagedRow>> StagedAsync(OfflineCPADbContext db)
        => (await new EfImportStore(db).GetAccountRowsAsync(_bank.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).ToList();

    [Fact]
    public async Task Unconfirmed_pdf_is_refused_the_same_way_a_csv_is()
    {
        using var db = NewDb();
        var exception = await Assert.ThrowsAsync<LedgerRuleException>(() => ImportAsync(db, FakePdf.WithPages(HeadedPage), null));
        Assert.Equal("Confirm how this bank signs amounts first.", exception.Message);
        Assert.Empty(await StagedAsync(db));
    }

    [Fact]
    public async Task Confirmed_two_page_pdf_stages_every_row_and_none_is_experimental()
    {
        using var db = NewDb();
        var staged = await ImportAsync(db, FakePdf.WithPages(HeadedPage, ContinuedPage), Signed);

        Assert.Equal(4, staged);
        var rows = await StagedAsync(db);
        Assert.Equal(new[] { -4.50m, 10.00m, -31.10m, -12.99m }, rows.OrderBy(r => r.Date).Select(r => r.Amount).ToArray());
        Assert.All(rows, r => Assert.False(r.IsExperimental));
    }

    [Fact]
    public async Task A_page_too_short_to_be_a_table_stops_the_import_instead_of_losing_its_row()
    {
        using var db = NewDb();
        var shortFirst = new (double, double, string)[]
        {
            (40, 700, "Date"), (200, 700, "Description"), (350, 700, "Amount"), (450, 700, "Balance"),
            (40, 686, "2026-01-02"), (200, 686, "COFFEE"), (350, 686, "-4.50"), (450, 686, "95.50"),
        };
        var exception = await Assert.ThrowsAsync<LedgerRuleException>(
            () => ImportAsync(db, FakePdf.WithPages(shortFirst, HeadedPage), Signed));
        Assert.Equal("Page 1 was not read as a table. Check it against your paper.", exception.Message);
        Assert.Empty(await StagedAsync(db));
    }

    [Fact]
    public async Task A_saved_bank_layout_imports_a_pdf_without_the_experimental_marker()
    {
        using var db = NewDb();
        await ImportAsync(db, FakePdf.WithPages(HeadedPage), Signed);
        await ImportAsync(db, FakePdf.WithPages(ContinuedPage.Prepend((450, 714, "Balance"))
            .Prepend((350, 714, "Amount")).Prepend((200, 714, "Description")).Prepend((40, 714, "Date"))
            .Append((40, 672, "2026-01-09")).Append((200, 672, "TEA")).Append((350, 672, "-1.41")).Append((450, 672, "60.00")).ToArray()), null);

        var rows = await StagedAsync(db);
        Assert.Equal(5, rows.Count);
        Assert.All(rows, r => Assert.False(r.IsExperimental));
    }

    [Fact]
    public async Task A_pdf_whose_balances_do_not_add_up_still_needs_review()
    {
        using var db = NewDb();
        var broken = new (double, double, string)[]
        {
            (40, 700, "Date"), (200, 700, "Description"), (350, 700, "Amount"), (450, 700, "Balance"),
            (40, 686, "2026-01-02"), (200, 686, "COFFEE"), (350, 686, "-4.50"), (450, 686, "95.50"),
            (40, 672, "2026-01-03"), (200, 672, "REFUND"), (350, 672, "10.00"), (450, 672, "105.50"),
            (40, 658, "2026-01-04"), (200, 658, "GAS"), (350, 658, "-31.10"), (450, 658, "11.00"),
        };
        await ImportAsync(db, FakePdf.WithPages(broken), Signed);

        Assert.Contains(await StagedAsync(db), r => r.BalanceCheckFailed);
    }

    [Fact]
    public async Task Headerless_pdf_is_refused_not_guessed()
    {
        using var db = NewDb();
        var headerless = new (double, double, string)[]
        {
            (40, 700, "2026-01-02"), (200, 700, "COFFEE"), (350, 700, "-4.50"), (450, 700, "95.50"),
        };
        await Assert.ThrowsAsync<LedgerRuleException>(() => ImportAsync(db, FakePdf.WithPages(headerless), Signed));
        Assert.Empty(await StagedAsync(db));
    }

    [Fact]
    public async Task A_second_table_with_dated_amounts_stops_the_import_with_a_fixed_sentence()
    {
        using var db = NewDb();
        var second = new (double, double, string)[]
        {
            (40, 700, "Date"), (200, 700, "Memo"), (350, 700, "Amount"),
            (40, 686, "2026-01-06"), (200, 686, "TEA"), (350, 686, "-3.25"),
            (40, 672, "2026-01-07"), (200, 672, "MILK"), (350, 672, "-2.10"),
            (40, 658, "2026-01-08"), (200, 658, "BREAD"), (350, 658, "-1.80"),
        };
        var exception = await Assert.ThrowsAsync<LedgerRuleException>(() => ImportAsync(db, FakePdf.WithPages(HeadedPage, second), Signed));
        Assert.Equal("Another table with dated amounts was not read. Check it against your paper.", exception.Message);
        Assert.Empty(await StagedAsync(db));
    }
}
