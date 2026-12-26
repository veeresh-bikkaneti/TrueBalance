using System.Globalization;
using Application.Interfaces;
using Application.Reports;

namespace Application.Backups;

/// <summary>
/// "Save a list of the &lt;n&gt; entries": the entries a restore would remove, as a
/// formula-safe CSV through the existing report exporter. Masked text, no tax IDs.
/// </summary>
public sealed class RemovedEntriesCsv(
    IBooksSummaryStore summaries,
    IReportExporter exporter,
    IPiiMasker masker,
    RestoreSessionStore sessions,
    IClock clock)
{
    public async Task<byte[]> HandleAsync(string restoreId, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        if (!Guid.TryParseExact(restoreId, "N", out var id))
        {
            throw new BackupException(BackupMessages.RestoreExpired);
        }

        var session = sessions.Get(id, now) ?? throw new BackupException(BackupMessages.RestoreExpired);
        var current = await summaries.ReadLiveSummaryAsync(ct);
        var backupIds = new HashSet<Guid>(session.BackupSummary.EntryIds);
        var removedIds = current.EntryIds.Where(e => !backupIds.Contains(e)).ToHashSet();

        var rows = await summaries.ReadRemovedEntriesAsync(removedIds, ct);
        var table = new List<IReadOnlyList<string>>();
        foreach (var row in rows.OrderBy(r => r.Date).ThenBy(r => r.EntryId))
        {
            table.Add(new[]
            {
                row.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.EntryId.ToString(),
                masker.MaskForDisplay(row.Memo),
                row.AccountCode,
                masker.Mask(row.AccountName),
                row.Status,
                row.ReversesEntryId?.ToString() ?? string.Empty,
                row.ReversedByEntryId is { } rev && removedIds.Contains(rev) ? "Yes" : string.Empty,
                row.Debit.ToString("0.00", CultureInfo.InvariantCulture),
                row.Credit.ToString("0.00", CultureInfo.InvariantCulture),
            });
        }

        var report = new ReportData(
            "removed-entries",
            "Entries a restore would remove",
            "Recordkeeping support only; not tax or legal advice",
            new[] { "Date", "Entry", "Memo", "Account", "Account name", "Status", "Reverses entry", "Reversal also removed", "Debit", "Credit" },
            table);
        return await exporter.ExportCsvAsync(report, ct);
    }
}
