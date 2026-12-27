using System.Globalization;
using Application.Expenses;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Reports;

/// <param name="Applies">False when these books have no Schedule C line 4.</param>
/// <param name="Purchases">Line 36: what the books posted to line 4 this tax year.</param>
public sealed record CostOfGoodsView(
    int Year, bool Applies, decimal Purchases, InventoryMethod? Method, bool? MethodChanged, decimal OpeningInventory,
    decimal Labor, decimal Materials, decimal OtherCosts, decimal ClosingInventory);

/// <summary>Schedule C Part III: purchases from the posted books, everything else as typed.</summary>
public sealed class GetCostOfGoods(
    ICostOfGoodsStore store, BuildReport reports, IBookSettingsStore settings, ITaxMapCatalog maps)
{
    public async Task<CostOfGoodsView> HandleAsync(int year, CancellationToken ct = default)
    {
        // A year with no tax form on file yet has no line 4 to feed.
        var book = await settings.GetAsync(ct);
        if (book is null || !maps.YearsFor(book.Chart).Contains(year))
            return new(year, false, 0m, null, null, 0m, 0m, 0m, 0m, 0m);

        // Read off the report itself, so line 36 can never disagree with line 4 (same basis, same rows).
        var rows = (await reports.HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, year), ct)).Report.Rows
            .Where(r => r[2] == BuildReport.CostOfGoodsLine).ToList();
        var posted = rows.FirstOrDefault(r => r[1] == "Subtotal")?[4];
        var a = await store.GetAsync(year, ct) ?? new CostOfGoodsAnswers { TaxYear = year };
        return new(year, rows.Count > 0,
            string.IsNullOrEmpty(posted) ? 0m : decimal.Parse(posted, NumberStyles.Number, CultureInfo.InvariantCulture),
            a.Method, a.MethodChanged, a.OpeningInventory, a.Labor, a.Materials, a.OtherCosts, a.ClosingInventory);
    }
}

public sealed class SaveCostOfGoods(ICostOfGoodsStore store, ILedgerStore ledger, IClock clock)
{
    public async Task HandleAsync(CostOfGoodsAnswers answers, CancellationToken ct = default)
    {
        answers.EnsureValid();
        await ledger.EnsureOpenForDateAsync(new DateOnly(answers.TaxYear, 12, 31), ct);
        await store.SaveAsync(answers, ct);
        await ExpenseTripAudit.TaxAnswersSavedAsync(ledger, clock, "Part III", answers.TaxYear, ct);
        await ledger.SaveChangesAsync(ct);
    }
}
