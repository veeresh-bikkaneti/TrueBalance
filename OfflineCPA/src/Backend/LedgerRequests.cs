// The request records the ledger endpoints bind to. They stay in the global
// namespace (no namespace declaration) because the endpoints and the tests
// reference them that way, as they did in Program.cs.
// BG-157: dates arrive as raw text so the route can run them through AppDateParser.
// Binding DateOnly via System.Text.Json refused M/d/yyyy and answered a bad date with
// an empty 400 that named no field.
public record LedgerLineRequest(Guid AccountId, decimal? Amount, string? Memo, decimal? Debit = null, decimal? Credit = null)
{
    /// <summary>
    /// TD-161: debit is positive, credit negative. A screen with two columns sends them so a
    /// negative typed into one is refused; a caller with one signed amount sends only that.
    /// </summary>
    public decimal SignedAmount()
    {
        if (Debit is null && Credit is null)
        {
            return Amount ?? 0m;
        }

        var debit = Debit ?? 0m;
        var credit = Credit ?? 0m;
        if (debit < 0m || credit < 0m)
        {
            throw new Domain.Ledger.LedgerRuleException("Use the other column instead of a negative amount.");
        }

        if ((debit == 0m) == (credit == 0m))
        {
            throw new Domain.Ledger.LedgerRuleException("Enter either a debit or a credit on a line, not both or neither.");
        }

        if (Amount is { } amount && amount != debit - credit)
        {
            throw new Domain.Ledger.LedgerRuleException("The amount does not match the debit and credit on this line.");
        }

        return debit - credit;
    }
}
public record CreateEntryRequest(string? Date, string Memo, Guid PeriodId, List<LedgerLineRequest> Lines, string? Reference = null);
public record ReverseEntryRequest(string? ReversalDate, string Memo);
public record ReopenPeriodRequest(string? Confirmation);
public record ReopenYearRequest(string? Phrase);
/// <summary>BG-154: the Close-the-year screen sends this after each unimported paper was added or left out on purpose.</summary>
public record CloseYearRequest(bool AllowUnimportedPapers);
