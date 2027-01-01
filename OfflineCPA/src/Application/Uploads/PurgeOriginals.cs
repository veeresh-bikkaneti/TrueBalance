using Application.Interfaces;
using Application.Ledger;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Uploads;

/// <summary>One original the purge leaves alone, and the plain reason it does.</summary>
public sealed record RefusedOriginal(Guid DocumentId, string FileName, string Reason);

/// <summary>
/// The purge's answer. <paramref name="Count"/> is how many originals the chosen year offers,
/// <paramref name="Refused"/> names the ones a kept link protects, and
/// <paramref name="LockedYears"/> is the only list the screen may offer (BG-010).
/// </summary>
public sealed record PurgeResult(bool Purged, int Deleted, string Warning, int? Year = null, int Count = 0,
    IReadOnlyList<RefusedOriginal>? Refused = null, IReadOnlyList<int>? LockedYears = null);

/// <summary>
/// BG-010: deletes the stored originals for one locked year, and only the ones nothing live still
/// links to. The vault used to delete every original at once with no year and no link check, so a
/// cleanup of one year's statements could take a receipt an expense still points at.
///
/// A kept receipt refuses its original, and so does a line still waiting in Sort and post: both are
/// work that has not reached the books, and the file is its evidence. A posted entry does not
/// refuse its original — the entry keeps its own values, so refusing there would make the whole
/// feature a no-op.
/// </summary>
public sealed class PurgeOriginals(IVaultControl vault, GetLockedYears lockedYears, IPaperStore papers,
    IImportStore imports, IExpenseStore expenses, IClock? clock = null)
{
    public const string Warning =
        "Keep tax records for as long as the IRS says they may be needed: often 3 years, " +
        "and 6 or 7 years or indefinitely in some cases; employment tax records at least 4 years. " +
        "See https://www.irs.gov/businesses/small-businesses-self-employed/how-long-should-i-keep-records " +
        "[Moderate 1/1] and ask your CPA. Purged files cannot be recovered.";

    public const string NoLockedYear = "Lock a year first: only a locked year's originals can be purged.";
    public const string YearNotLocked = "That year is not locked. Lock it before purging its originals.";

    /// <param name="year">The year to purge. Null picks the oldest locked year.</param>
    /// <param name="confirm">False answers what would go and deletes nothing.</param>
    public async Task<PurgeResult> HandleAsync(int? year, bool confirm, CancellationToken cancellationToken = default)
    {
        var offeredYears = await lockedYears.HandleAsync(cancellationToken);
        if (offeredYears.Count == 0) throw new LedgerRuleException(NoLockedYear);

        var chosen = year ?? offeredYears[0];
        if (!offeredYears.Contains(chosen)) throw new LedgerRuleException(YearNotLocked);

        var originals = await OriginalsAsync(cancellationToken);
        var offered = originals.Where(original => original.Year == chosen && original.Blockers.Count == 0).ToList();
        var refused = originals
            .Where(original => original.Year == chosen && original.Blockers.Count > 0)
            .Select(original => new RefusedOriginal(original.DocumentId, original.FileName,
                string.Join(" ", original.Blockers)))
            .ToList();

        if (!confirm)
        {
            return new PurgeResult(false, 0, Warning, chosen, offered.Count, refused, offeredYears);
        }

        var deleted = await vault.PurgeOriginalsAsync(offered.Select(original => original.DocumentId).ToList(),
            cancellationToken);
        return new PurgeResult(true, deleted, Warning, chosen, offered.Count, refused, offeredYears);
    }

    /// <summary>Every original with the year it belongs to and whatever live link protects it.</summary>
    private async Task<List<Original>> OriginalsAsync(CancellationToken ct)
    {
        var batches = await imports.GetBatchesAsync(ct);
        var rowsByDocument = new Dictionary<Guid, (List<DateOnly> Dates, int Waiting)>();
        foreach (var batch in batches)
        {
            foreach (var row in await imports.GetRowsAsync(batch.Id, ct, includeDiscarded: true))
            {
                if (!rowsByDocument.TryGetValue(row.DocumentId, out var found))
                {
                    found = (new List<DateOnly>(), 0);
                }

                found.Dates.Add(row.Date);
                if (row.Status is StagedRowStatus.Pending or StagedRowStatus.Duplicate)
                {
                    found.Waiting++;
                }

                rowsByDocument[row.DocumentId] = found;
            }
        }

        var receipts = (await expenses.ListAsync(ct))
            .Where(expense => expense.ReceiptPaperId is not null)
            .Select(expense => expense.ReceiptPaperId!.Value)
            .ToHashSet();

        // One entry per stored document. A paper names it; a batch from before the inbox has no name
        // of its own, because the import path never stored one, so it is named for what it is.
        var named = (await papers.ListAsync(ct)).ToDictionary(paper => paper.Id, paper => paper.FileName);
        var years = new Dictionary<Guid, int>();
        foreach (var paper in await papers.ListAsync(ct))
        {
            years[paper.Id] = LocalYear(paper.CreatedUtc);
        }

        var originals = new List<Original>();
        foreach (var batch in batches)
        {
            // A batch's own created time only settles the year when no line from it carries a date.
            years.TryAdd(batch.DocumentId, LocalYear(batch.CreatedAtUtc));
        }

        foreach (var documentId in years.Keys.Concat(rowsByDocument.Keys).Distinct())
        {
            rowsByDocument.TryGetValue(documentId, out var rows);
            var dates = rows.Dates ?? new List<DateOnly>();
            var year = dates.Count > 0 ? dates.Min().Year : years.GetValueOrDefault(documentId);
            var blockers = new List<string>();
            if (receipts.Contains(documentId))
            {
                blockers.Add("A kept receipt still uses this file.");
            }

            if (rows.Waiting > 0)
            {
                blockers.Add(rows.Waiting == 1
                    ? "1 line from this file is still waiting in Sort and post."
                    : $"{rows.Waiting} lines from this file are still waiting in Sort and post.");
            }

            var name = named.TryGetValue(documentId, out var fileName) ? fileName : "A statement original";
            originals.Add(new Original(documentId, name, year, blockers));
        }

        // BG-242: only originals whose file the vault still holds. The paper, batch and row
        // records outlive the file, so without this check the preview kept offering a year
        // whose originals were already purged. The blockers above still protect every file
        // that does exist; a record whose file is gone has nothing left to purge or keep.
        var stored = await vault.StoredDocumentIdsAsync(ct);
        return originals.Where(original => stored.Contains(original.DocumentId)).ToList();
    }

    // Stored times are UTC; the year a person uploaded in is their own clock's, so Dec 31 evening stays in Dec.
    private int LocalYear(DateTime storedUtc) => PaperAddChecks.LocalTime(storedUtc, clock?.Zone ?? TimeZoneInfo.Local).Year;

    private sealed record Original(Guid DocumentId, string FileName, int Year, List<string> Blockers);
}
