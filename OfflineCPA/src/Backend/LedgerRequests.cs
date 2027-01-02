// The request records the ledger endpoints bind to. They stay in the global
// namespace (no namespace declaration) because the endpoints and the tests
// reference them that way, as they did in Program.cs.
// BG-157: dates arrive as raw text so the route can run them through AppDateParser.
// Binding DateOnly via System.Text.Json refused M/d/yyyy and answered a bad date with
// an empty 400 that named no field.
// A line is either one signed amount (plus is a debit), or the two columns as typed. Only the
// columns can show a minus typed on the wrong side, so the journal screen sends those.
public record LedgerLineRequest(Guid AccountId, decimal? Amount, string? Memo, decimal? Debit = null, decimal? Credit = null);
public record CreateEntryRequest(string? Date, string Memo, Guid PeriodId, List<LedgerLineRequest> Lines, string? Reference = null);
public record ReverseEntryRequest(string? ReversalDate, string Memo);
public record ReopenPeriodRequest(string? Confirmation, string? Reason = null);
public record ReopenYearRequest(string? Phrase, string? Reason = null);
/// <summary>BG-154: the Close-the-year screen sends this after each unimported paper was added or left out on purpose.</summary>
public record CloseYearRequest(bool AllowUnimportedPapers);
