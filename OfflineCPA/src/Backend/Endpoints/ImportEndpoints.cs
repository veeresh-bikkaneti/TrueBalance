using Application.Imports;
using Application.Interfaces;
using Application.Ledger;
using Application.Papers.Ports;
using Application.Vendors;
using Domain.Ledger;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Backend.Endpoints;

public sealed record ImportBatchRequest(Guid BankAccountId, string? BankName, ConfirmedLayout? Layout = null);

public sealed record PostRowRequest(Guid CategoryAccountId, bool AllowDuplicate = false, bool Reviewed = false,
    Guid? VendorId = null, IReadOnlyList<SplitLine>? SplitLines = null, bool AllowSecondTransfer = false);

public sealed record MatchRequest(Guid EntryId);

public sealed record UnmatchRequest(Guid OtherRowId);

/// <summary>Thin import routes: bind, call one use case, map rule violations to 400 or 409.</summary>
public static class ImportEndpoints
{
    public static void MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        // Watched files get their batch id here; there is no other way to learn it.
        // BG-192: each batch carries its source paper's file name so two batches of the
        // same extension on the same day still read as different rows on the Sort screen.
        app.MapGet("/api/imports", async (IImportStore store, [FromServices] IPaperStore papers, CancellationToken ct) =>
        {
            var batches = await store.GetBatchesAsync(ct);
            var waiting = await store.WaitingCountsAsync(ct);
            var result = new List<object>(batches.Count);
            foreach (var batch in batches)
            {
                var sourceName = batch.FileName;
                var paper = await papers.FindAsync(batch.DocumentId, ct);
                if (paper is not null)
                    sourceName = paper.FileName;
                result.Add(new
                {
                    batch.Id,
                    batch.DocumentId,
                    batch.Extension,
                    batch.Status,
                    batch.FailureReason,
                    batch.CreatedAtUtc,
                    batch.BalanceCheck,
                    batch.BalanceReason,
                    batch.ResetCount,
                    batch.LastResetAtUtc,
                    sourceName,
                    waiting = waiting.GetValueOrDefault(batch.Id),
                });
            }
            return Results.Ok(result);
        });

        app.MapPost("/api/imports/{batchId:guid}/import",
            (Guid batchId, ImportBatchRequest request, ImportStatement useCase, IPiiMasker masker, CancellationToken ct)
                => RunAsync(masker, async () => new
                {
                    rows = await useCase.HandleAsync(new ImportStatementCommand(
                        batchId, request.BankAccountId, request.BankName, request.Layout), ct)
                }));

        app.MapGet("/api/imports/{batchId:guid}/layout-preview",
            (Guid batchId, string? bankName, Guid? bankAccountId, int? tableIndex, PreviewCsvLayout useCase,
                    IPiiMasker masker, CancellationToken ct)
                => RunAsync(masker, () => useCase.HandleAsync(batchId, bankName, bankAccountId, tableIndex, ct)));

        app.MapPost("/api/imports/{batchId:guid}/discard",
            (Guid batchId, DiscardStagedBatch useCase, IPiiMasker masker, CancellationToken ct)
                => RunAsync(masker, async () => new { discarded = await useCase.HandleAsync(batchId, ct) }));

        // BG-244: a staged paper batch whose single Amount column carries no signs asks for the
        // direction here; the pick restates the staged rows (POST) after the screen showed the
        // warning and the three radios (GET).
        app.MapGet("/api/imports/{batchId:guid}/amount-direction",
            (Guid batchId, [FromServices] GetStagedAmountDirection useCase, IPiiMasker masker, CancellationToken ct)
                => RunAsync(masker, () => useCase.HandleAsync(batchId, ct)));

        app.MapPost("/api/imports/{batchId:guid}/amount-direction",
            (Guid batchId, AmountDirectionRequest request, [FromServices] ApplyStagedAmountDirection useCase,
                    IPiiMasker masker, CancellationToken ct)
                => RunAsync(masker, async () => new { rows = await useCase.HandleAsync(batchId, request.Choice, ct) }));

        app.MapGet("/api/imports/{batchId:guid}/rows", async (Guid batchId, ImportReview review, SplitStagedRow split,
            ImportReviewMemory memory, CancellationToken ct, bool includeDiscarded = false) =>
        {
            var result = new List<object>();
            foreach (var item in await review.ForBatchAsync(batchId, ct, includeDiscarded))
            {
                var lines = memory.SplitFor(item.Row.Id);
                var gate = await split.ReviewAsync(item.Row.Id, lines, ct);
                result.Add(new
                {
                    row = item.Row,
                    suggestedCategoryAccountId = item.SuggestedCategoryAccountId,
                    label = item.Label,
                    pairRowId = item.PairRowId,
                    pairAccountId = item.PairAccountId,
                    bookedEntryId = item.Booked?.EntryId,
                    bookedAccountId = item.Booked?.OtherAccountId,
                    // BG-236: set when an already-posted card expense holds this line, so the
                    // screen can say so in its own words instead of "the other account".
                    bookedFromExpense = item.Booked?.FromExpense ?? false,
                    splitLines = lines,
                    canPost = gate.CanPost
                });
            }
            return Results.Ok(result);
        });

        app.MapPost("/api/imports/rows/{rowId:guid}/post",
            (Guid rowId, PostRowRequest request, PostStagedRow single, SplitStagedRow split, ImportReviewMemory memory,
                    IPiiMasker masker, CancellationToken ct)
                => RunAsync(masker, async () =>
                {
                    if (request.SplitLines is { Count: > 0 })
                    {
                        memory.RememberSplit(rowId, request.SplitLines);
                        return new
                        {
                            id = await split.PostAsync(rowId, request.SplitLines, request.AllowDuplicate, request.Reviewed, "local", ct,
                                request.AllowSecondTransfer)
                        };
                    }
                    return new
                    {
                        id = await single.HandleAsync(new PostStagedRowCommand(
                            rowId, request.CategoryAccountId, request.AllowDuplicate, request.Reviewed, "local", request.VendorId,
                            request.AllowSecondTransfer), ct)
                    };
                }));

        app.MapPost("/api/imports/rows/{rowId:guid}/match",
            (Guid rowId, MatchRequest request, MatchStagedRow useCase, IPiiMasker masker, CancellationToken ct)
                => RunAsync(masker, async () =>
                {
                    await useCase.HandleAsync(rowId, request.EntryId, ct);
                    return new { matched = true };
                }));

        app.MapPost("/api/imports/rows/{rowId:guid}/unmatch",
            (Guid rowId, UnmatchRequest request, ImportReview review) =>
            {
                review.Unmatch(rowId, request.OtherRowId);
                return Results.Ok(new { unmatched = true });
            });

        // The old CSV profile route is gone: saved paper templates replace it (see /api/templates).
    }

    private static async Task<IResult> RunAsync<T>(IPiiMasker masker, Func<Task<T>> action)
        => await ApiErrors.RunAsync(masker, action);
}
