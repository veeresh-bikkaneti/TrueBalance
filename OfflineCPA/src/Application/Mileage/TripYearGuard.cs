using Application.Interfaces;
using Domain.Ledger;

namespace Application.Mileage;

/// <summary>One tax-year rule for every way a trip enters the log. A trip dated outside the book's
/// tax year would be saved and then hidden by the year filter, so it is refused instead, before
/// anything is stored. Books without a tax year yet place no limit.</summary>
public static class TripYearGuard
{
    public static async Task EnsureInTaxYearAsync(IBookSettingsStore settings, DateOnly date, CancellationToken ct = default)
    {
        var books = await settings.GetAsync(ct);
        if (books is not null && books.TaxYear > 0 && date.Year != books.TaxYear)
            throw new LedgerRuleException($"That trip is outside the {books.TaxYear} books.");
    }
}
