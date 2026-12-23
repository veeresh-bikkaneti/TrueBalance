using System.Globalization;
using System.Text.RegularExpressions;

namespace Application.Reconciliation;

/// <summary>One parsed reconciliation audit marker.</summary>
public sealed record ReconciliationMarker(
    Guid AccountId,
    DateOnly Through,
    bool Undone,
    int ClearedLines,
    decimal StatementEndingBalance,
    decimal Difference);

/// <summary>
/// The one place that writes and reads the reconciliation audit marker, so the writer and
/// the reader can never drift. Finishing and undoing a reconciliation leave an audit row
/// whose details carry the statement end date and — since BG-238 — the account id, so the
/// reconciliation state of each account can be read back (the CPA packet's reconciliation
/// report and the reports screen's reconciliation note). The account id is an internal
/// identifier, never a name or an account number; markers written before BG-238 carry no
/// account and stay unattributable, which reads as "not reconciled" — the safe direction.
/// </summary>
public static class ReconciliationMarkerText
{
    public const string DetailsPrefix = "reconciliation through ";

    private static readonly Regex Pattern = new(
        @"^reconciliation through (?<through>\d{4}-\d{2}-\d{2})" +
        @"(?:: (?<cleared>\d+) cleared lines, ending balance (?<ending>-?\d+(?:\.\d+)?), difference (?<difference>-?\d+(?:\.\d+)?))?" +
        @"(?<undone> undone)?; account (?<account>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The details a finished reconciliation writes, account included.</summary>
    public static string Finish(DateOnly through, int clearedLines, decimal statementEndingBalance, decimal difference, Guid accountId)
        => DetailsPrefix
           + through.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
           + $": {clearedLines.ToString(CultureInfo.InvariantCulture)} cleared lines, ending balance "
           + statementEndingBalance.ToString("0.00", CultureInfo.InvariantCulture)
           + ", difference "
           + difference.ToString("0.00", CultureInfo.InvariantCulture)
           + $"; account {accountId}";

    /// <summary>The details an undo writes, account included.</summary>
    public static string Undo(DateOnly through, Guid accountId)
        => DetailsPrefix + through.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + $" undone; account {accountId}";

    /// <summary>True when the details are a reconciliation marker that names its account.</summary>
    public static bool TryParse(string? details, out ReconciliationMarker marker)
    {
        marker = null!;
        if (string.IsNullOrEmpty(details))
            return false;
        var match = Pattern.Match(details);
        if (!match.Success)
            return false;
        if (!Guid.TryParse(match.Groups["account"].Value, out var accountId))
            return false;
        if (!DateOnly.TryParseExact(match.Groups["through"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var through))
            return false;
        var undone = match.Groups["undone"].Success;
        var cleared = undone ? 0 : int.Parse(match.Groups["cleared"].Value, CultureInfo.InvariantCulture);
        var ending = undone ? 0m : decimal.Parse(match.Groups["ending"].Value, CultureInfo.InvariantCulture);
        var difference = undone ? 0m : decimal.Parse(match.Groups["difference"].Value, CultureInfo.InvariantCulture);
        marker = new ReconciliationMarker(accountId, through, undone, cleared, ending, difference);
        return true;
    }
}
