using System.Security.Cryptography;
using Application.Interfaces;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;

namespace Application.Papers;

/// <summary>
/// BG-301: the one rule for "this paper was already added". Only a paper that was added counts: a copy
/// that is still waiting put nothing in the books, so it blocks nobody. Neither does a paper whose import
/// was discarded. The contents are read back
/// through the vault and hashed; the inbox is small.
/// </summary>
public sealed class PaperCopies(IPaperStore papers, IDocumentVault vault, IImportStore imports)
{
    /// <summary>The earliest added paper with this content, or null.</summary>
    public async Task<PaperRecord?> FindAddedAsync(string hash, Guid? except, CancellationToken ct)
    {
        foreach (var paper in await SameContentAsync(hash, except, ct))
            if (await IsAddedAsync(paper, ct)) return paper;
        return null;
    }

    /// <summary>
    /// Older versions flagged a copy of a paper nobody had added. That flag is taken back here, before
    /// the checks run. A paper whose content cannot be read keeps its flag.
    /// </summary>
    public async Task ClearStaleFlagAsync(PaperRecord paper, CancellationToken ct)
    {
        if (!paper.IsDuplicate || await HashAsync(paper, ct) is not { } hash) return;
        if (await FindAddedAsync(hash, paper.Id, ct) is null) Unflag(paper);
    }

    /// <summary>Called when an import is discarded: with no added copy left, no paper with this content is a duplicate.</summary>
    public async Task FreeCopiesAsync(Guid paperId, CancellationToken ct)
    {
        if (await papers.FindAsync(paperId, ct) is not { } paper || await HashAsync(paper, ct) is not { } hash) return;
        if (await FindAddedAsync(hash, except: null, ct) is not null) return;
        foreach (var copy in (await SameContentAsync(hash, except: null, ct)).Where(p => p.IsDuplicate)) Unflag(copy);
    }

    /// <summary>Called when a paper is added: every waiting copy of it becomes the duplicate.</summary>
    public async Task FlagWaitingCopiesAsync(PaperRecord added, CancellationToken ct)
    {
        if (await HashAsync(added, ct) is not { } hash) return;
        foreach (var copy in await SameContentAsync(hash, added.Id, ct))
            if (!await IsAddedAsync(copy, ct)) Flag(copy, added);
    }

    /// <summary>The bool survives every later step; the status word is what the inbox shows (BG-182).</summary>
    public static void Flag(PaperRecord copy, PaperRecord added)
    {
        copy.IsDuplicate = true;
        if (!copy.LeftOutOnPurpose) copy.Status = "Duplicate";
        copy.ErrorMessage = $"Same content as {added.FileName}.";
    }

    private static void Unflag(PaperRecord paper)
    {
        paper.IsDuplicate = false;
        paper.ErrorMessage = null;
        if (paper.Status == "Duplicate") paper.Status = "Needs you";
    }

    /// <summary>
    /// The ready stage stays done after a discard, so the import has the last word. The row status is
    /// checked here too, because a discard asks before it saves.
    /// </summary>
    private async Task<bool> IsAddedAsync(PaperRecord paper, CancellationToken ct)
    {
        if (paper.ReadyStage != PaperStageState.Done || paper.IsDuplicate) return false;
        var batches = (await imports.GetBatchesAsync(ct)).Where(b => b.DocumentId == paper.Id).ToList();
        foreach (var batch in batches)
            if ((await imports.GetRowsAsync(batch.Id, ct)).Any(r => r.Status != StagedRowStatus.Discarded)) return true;
        return batches.Count == 0;
    }

    private async Task<IReadOnlyList<PaperRecord>> SameContentAsync(string hash, Guid? except, CancellationToken ct)
    {
        var same = new List<PaperRecord>();
        foreach (var paper in (await papers.ListAsync(ct)).Where(p => p.Id != except).OrderBy(p => p.CreatedUtc))
            if (await HashAsync(paper, ct) == hash) same.Add(paper);
        return same;
    }

    private async Task<string?> HashAsync(PaperRecord paper, CancellationToken ct)
    {
        // BG-220: a .qfx file is stored under .qfx but its format reads back as ofx, whose
        // canonical extension is .ofx. Without the second try its bytes are never found.
        await using var stream = await vault.OpenReadAsync(paper.Id, Papers.ExtensionOf(paper.Format), ct)
            ?? (paper.Format == PaperFormat.Ofx ? await vault.OpenReadAsync(paper.Id, ".qfx", ct) : null);
        return stream is null ? null : Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }
}
