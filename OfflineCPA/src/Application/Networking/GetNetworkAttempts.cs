using Application.Interfaces;

using Domain.Entities;
using Domain.Enums;

namespace Application.Networking;

/// <summary>One gate attempt as shown in Settings: when, what tried, the host only, and the result.</summary>
public sealed record NetworkAttemptRow(DateTime OccurredAtUtc, string Adapter, string Host, bool Allowed);

public sealed record NetworkAttemptsResult(IReadOnlyList<NetworkAttemptRow> Attempts, int Blocked, int Allowed);

/// <summary>
/// Reads gate attempts from the append-only audit log. Nothing new is stored:
/// only the sanitized adapter name and host already in the row are surfaced,
/// never a path, query, full URL, or any other field.
/// </summary>
public sealed class GetNetworkAttempts(ILedgerStore store)
{
    public const int DefaultTake = 200;
    public const int MaxTake = 1000;

    private static readonly LedgerAction[] GateActions = [LedgerAction.NetworkGateDenied, LedgerAction.NetworkGateGranted];

    public async Task<NetworkAttemptsResult> HandleAsync(int? take, CancellationToken ct = default)
    {
        var limit = !take.HasValue || take.Value < 1 ? DefaultTake : Math.Min(take.Value, MaxTake);
        var rows = await store.GetAuditRecordsAsync(GateActions, limit, ct);
        var attempts = rows.Select(Parse).OfType<NetworkAttemptRow>().ToList();
        // Counts cover every gate attempt, not just the returned page.
        var counts = await store.CountAuditRecordsByActionAsync(GateActions, ct);
        return new NetworkAttemptsResult(attempts,
            counts.GetValueOrDefault(LedgerAction.NetworkGateDenied),
            counts.GetValueOrDefault(LedgerAction.NetworkGateGranted));
    }

    /// <summary>
    /// Parses the fixed "network denied: {adapter} {host}" / "network granted: ..." summary written by
    /// LedgerNetworkAttemptLog. Anything beyond the host token is dropped; a row that does not match
    /// the shape is skipped rather than shown.
    /// </summary>
    internal static NetworkAttemptRow? Parse(LedgerAuditRecord record)
    {
        const string denied = "network denied: ";
        const string granted = "network granted: ";
        var details = record.Details ?? string.Empty;
        bool allowed;
        string rest;
        if (details.StartsWith(denied, StringComparison.Ordinal))
        {
            allowed = false;
            rest = details[denied.Length..];
        }
        else if (details.StartsWith(granted, StringComparison.Ordinal))
        {
            allowed = true;
            rest = details[granted.Length..];
        }
        else
        {
            return null;
        }

        var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        // Host only: keep the leading run of the sanitized host charset and drop
        // any path, query, user info or extra text a row may carry.
        var hostToken = parts[1];
        var hostLength = hostToken.TakeWhile(IsHostChar).Count();
        if (hostLength == 0)
        {
            return null;
        }

        return new NetworkAttemptRow(record.OccurredAtUtc, parts[0], hostToken[..hostLength], allowed);
    }

    private static bool IsHostChar(char c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or ':';
}
