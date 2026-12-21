using Application.Interfaces;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Papers;

/// <summary>
/// BG-186 (decision 11): every check Add runs, in one place, so the check screen runs the same ones
/// and never shows Ready on a paper Add would refuse. Add throws the sentence; the review route
/// returns it. The kind's own part covers only what the check screen cannot fix by typing.
/// </summary>
public static class PaperAddChecks
{
    /// <summary>
    /// The sentence Add would refuse with, or null when Add would go ahead. The year lock is the
    /// one guard Add runs before it has a paper, so it is asked here through its own extension.
    /// </summary>
    public static async Task<string?> RefusalAsync(ILedgerStore ledger, PaperRecord paper, IPaperKind kind,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, IReadOnlyCollection<int>? skipRows,
        CancellationToken ct = default)
    {
        // BG-177: the same guard Add runs, answered as a sentence instead of a throw.
        if (await ledger.FindLockedThroughAsync(ct) is { } through)
            return $"The books are locked through {through:yyyy-MM-dd}. Unlock the books first.";

        return Refusal(paper, kind, records, bankAccountId, skipRows);
    }

    /// <summary>The paper-level checks, then the kind's own; null when Add would go ahead.</summary>
    public static string? Refusal(PaperRecord paper, IPaperKind kind, IReadOnlyList<KindRecord> records,
        Guid? bankAccountId, IReadOnlyCollection<int>? skipRows)
    {
        // BG-190: an already-added paper is refused, so a second Add can never stage the same rows twice.
        if (paper.ReadyStage == PaperStageState.Done)
            return "This paper was already added. Nothing was saved twice.";

        return RefusalCore(paper, kind, records, bankAccountId, skipRows);
    }

    /// <summary>
    /// BG-219: the checks a recovering Add still runs — every one except the already-added
    /// check the recovery exists to get past. A paper marked added with no rows anywhere is
    /// re-staged, but a duplicate is still refused and the kind's own check still holds.
    /// </summary>
    public static string? RefusalForRecovery(PaperRecord paper, IPaperKind kind, IReadOnlyList<KindRecord> records,
        Guid? bankAccountId, IReadOnlyCollection<int>? skipRows)
        => RefusalCore(paper, kind, records, bankAccountId, skipRows);

    /// <summary>The shared checks: the duplicate flag, the stage gate, then the kind's own.</summary>
    private static string? RefusalCore(PaperRecord paper, IPaperKind kind, IReadOnlyList<KindRecord> records,
        Guid? bankAccountId, IReadOnlyCollection<int>? skipRows)
    {
        // BG-182: a duplicate paper (same content hash as an earlier inbox paper) is refused
        // at Add. The flag is the ingest-time bool, not the status word, so no layout step can
        // talk its way past.
        if (paper.IsDuplicate || paper.Status == "Duplicate")
            return $"This paper was already added on {paper.CreatedUtc:yyyy-MM-dd}. {paper.ErrorMessage}";

        if (paper.ReadyStage != PaperStageState.NeedsYou && paper.ReadyStage != PaperStageState.Done)
            return "Finish the checks first.";

        return kind.AddRefusal(paper, records, bankAccountId, skipRows);
    }
}
