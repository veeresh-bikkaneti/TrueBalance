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
    decimal Labor, decimal Materials, decimal OtherCosts, decimal ClosingInventory, decimal Line35, decimal Line40, decimal Line41, decimal Line42, string? InventoryAccounts,
    IReadOnlyList<string> Warnings);

/// <summary>Part III lines 35 to 41. The report and the screen both read 40 and 42 from here (TD-093).</summary>
public sealed record CostOfGoodsLines(
    decimal Line35, decimal Line36, decimal Line37, decimal Line38, decimal Line39, decimal Line41)
{
    public decimal Line40 => Line35 + Line36 + Line37 + Line38 + Line39;
    public decimal Line42 => Line40 - Line41;

    /// <param name="posted">What the books posted to line 4 this tax year.</param>
    /// <param name="stock">
    /// Set once an inventory account is in use: it then owns lines 35 and 41, and line 36 is what was
    /// posted to line 4 plus the change in stock, so purchases count once however they were booked (TD-042).
    /// </param>
    public static CostOfGoodsLines From(decimal posted, CostOfGoodsAnswers? typed, InventoryBooks? stock) => new(
        stock?.Opening ?? typed?.OpeningInventory ?? 0m,
        stock is null ? posted : posted + stock.Closing - stock.Opening,
        typed?.Labor ?? 0m, typed?.Materials ?? 0m, typed?.OtherCosts ?? 0m,
        stock?.Closing ?? typed?.ClosingInventory ?? 0m);
}

/// <summary>Inventory at the start and end of a tax year, as the inventory-kind accounts hold it.</summary>
public sealed record InventoryBooks(decimal Opening, decimal Closing, string Accounts)
{
    private const string CountHint = "post your year-end count against Cost of Goods Sold (5000)";

    /// <summary>Signs that the year-end count is missing or wrong.</summary>
    public IEnumerable<string> Warnings(decimal costOfGoodsSold)
    {
        if (Closing < 0m)
            yield return $"Inventory at end of year (line 41) is below zero: more came out of inventory than went in. Check your purchases, then {CountHint}.";
        else if (costOfGoodsSold == 0m && Closing > Opening)
            yield return $"Cost of goods sold is 0.00 while inventory grew. If you sold goods, {CountHint}.";
    }

    /// <summary>Null while no inventory-kind account has a balance or any activity in the year.</summary>
    /// <param name="throughYearEnd">Every posted line up to December 31 of the tax year.</param>
    public static InventoryBooks? Read(
        int year, string chart, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> throughYearEnd)
    {
        var stock = accounts.Where(a => a.Kind == AccountKind.Inventory).ToDictionary(a => a.Id, a => a.Code);
        var held = throughYearEnd.Where(l => stock.ContainsKey(l.AccountId)).ToList();
        var newYear = new DateOnly(year, 1, 1);
        var before = held.Where(l => l.Date < newYear).Sum(l => l.Amount);
        var during = held.Where(l => l.Date >= newYear).ToList();
        if (before == 0m && during.Count == 0) return null;

        // Stock entered as a starting balance after January 1 was on hand at the start, not bought.
        var equityCode = PostOpeningBalances.EquityCodeFor(chart);
        var equity = accounts.Where(a => a.Kind == AccountKind.StartingBalances || a.Code == equityCode)
            .Select(a => a.Id).ToHashSet();
        var startingEntries = throughYearEnd.Where(l => equity.Contains(l.AccountId)).Select(l => l.EntryId).ToHashSet();
        return new(
            before + during.Where(l => startingEntries.Contains(l.EntryId)).Sum(l => l.Amount),
            before + during.Sum(l => l.Amount),
            string.Join(", ", held.Select(l => stock[l.AccountId]).Distinct().Order(StringComparer.Ordinal)));
    }
}

/// <summary>Schedule C Part III: purchases from the posted books, inventory from its account if used, the rest as typed.</summary>
public sealed class GetCostOfGoods(
    ICostOfGoodsStore store, BuildReport reports, IBookSettingsStore settings, ITaxMapCatalog maps, ILedgerStore ledger)
{
    public async Task<CostOfGoodsView> HandleAsync(int year, CancellationToken ct = default)
    {
        // A year with no tax form on file yet has no line 4 to feed.
        var book = await settings.GetAsync(ct);
        if (book is null || !maps.YearsFor(book.Chart).Contains(year))
            return new(year, false, 0m, null, null, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, null, Array.Empty<string>());

        // Read off the report itself, so line 36 can never disagree with line 4 (same basis, same rows).
        var rows = (await reports.HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, year), ct)).Report.Rows
            .Where(r => r[2] == BuildReport.CostOfGoodsLine).ToList();
        var posted = rows.FirstOrDefault(r => r[1] == "Subtotal")?[4];
        var a = await store.GetAsync(year, ct) ?? new CostOfGoodsAnswers { TaxYear = year };
        var purchases = string.IsNullOrEmpty(posted) ? 0m : decimal.Parse(posted, NumberStyles.Number, CultureInfo.InvariantCulture);
        var stock = InventoryBooks.Read(year, book.Chart, await ledger.GetAccountsAsync(ct),
            await ledger.GetLedgerLinesAsync(DateOnly.MinValue, new DateOnly(year, 12, 31), ct));
        var lines = CostOfGoodsLines.From(purchases, a, stock);
        return new(year, rows.Count > 0, lines.Line36,
            a.Method, a.MethodChanged, a.OpeningInventory, a.Labor, a.Materials, a.OtherCosts, a.ClosingInventory,
            lines.Line35, lines.Line40, lines.Line41, lines.Line42, stock?.Accounts,
            stock?.Warnings(lines.Line42).ToList() ?? (IReadOnlyList<string>)Array.Empty<string>());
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
