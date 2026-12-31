namespace Domain.Ledger;

/// <summary>
/// A bank line or entry already holds this money. The person either uses that line, or confirms it is a different payment.
/// <see cref="MatchedLineId"/> is the staged row id or the entry id that matched. The sentence names no personal data.
/// </summary>
public sealed class PossibleDuplicateException(string message, Guid matchedLineId) : LedgerRuleException(message)
{
    public Guid MatchedLineId { get; } = matchedLineId;
}
