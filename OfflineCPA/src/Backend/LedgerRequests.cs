// The request records the ledger endpoints bind to. They stay in the global
// namespace (no namespace declaration) because the endpoints and the tests
// reference them that way, as they did in Program.cs.
public record LedgerLineRequest(Guid AccountId, decimal Amount, string? Memo);
public record CreateEntryRequest(DateOnly Date, string Memo, Guid PeriodId, List<LedgerLineRequest> Lines, string? Reference = null);
public record ReverseEntryRequest(DateOnly ReversalDate, string Memo);
public record ReopenPeriodRequest(string? Confirmation);
public record ReopenYearRequest(string? Phrase);
/// <summary>BG-154: the Close-the-year screen sends this after each unimported paper was added or left out on purpose.</summary>
public record CloseYearRequest(bool AllowUnimportedPapers);
