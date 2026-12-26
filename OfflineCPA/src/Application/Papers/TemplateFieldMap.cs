using Application.Papers.Ports;

namespace Application.Papers;

/// <summary>
/// One row the kind could not turn into a record, with the masked text the person can recognise,
/// so nothing is dropped silently (BG-215).
/// </summary>
/// <param name="SkippedLine">BG-286: set on a line above the header, which a person can add by hand.</param>
public sealed record NotReadLine(int Row, string Text, string Reason, int? SkippedLine = null);

/// <summary>
/// The one place a field map is checked before it is stored (BG-216): the same rule runs when a
/// paper saves a template and when a saved template is corrected, so the two can never disagree.
/// </summary>
public static class TemplateFieldMap
{
    /// <exception cref="Domain.Ledger.LedgerRuleException">A column is off the paper, or a needed field has no column.</exception>
    public static void Check(IPaperKind kind, IReadOnlyDictionary<string, FieldMapEntry?> map,
        IReadOnlyList<string> headers)
    {
        foreach (var entry in map.Values)
        {
            if (entry?.Column is { } column && (column < 0 || column >= headers.Count))
            {
                throw new Domain.Ledger.LedgerRuleException("A mapped column is not on this paper.");
            }
        }

        var missing = kind.MissingNeeded(map, headers);
        if (missing.Count > 0)
        {
            throw new Domain.Ledger.LedgerRuleException($"Map the {missing[0]} column first.");
        }
    }
}
