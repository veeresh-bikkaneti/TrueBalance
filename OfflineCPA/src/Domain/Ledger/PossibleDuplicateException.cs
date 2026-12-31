namespace Domain.Ledger;

/// <summary>
/// A bank line or entry already holds this money. The person either uses that line, or confirms it is a different payment.
/// <see cref="MatchedLineId"/> is the staged row id or the entry id that matched. The sentence names no personal data.
/// </summary>
public sealed class PossibleDuplicateException(string message, Guid matchedLineId, MatchedLine matched)
    : LedgerRuleException(message)
{
    public Guid MatchedLineId { get; } = matchedLineId;
    /// <summary>What matched, so the person can look before choosing. The memo is masked on the way out.</summary>
    public MatchedLine Matched { get; } = matched;
}

public sealed record MatchedLine(DateOnly Date, decimal Amount, string Memo);
