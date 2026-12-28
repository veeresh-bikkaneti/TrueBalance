using Application.Interfaces;
using Application.Reconciliation;
using Domain.Ledger;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>Request body for finishing a reconciliation.</summary>
public sealed record ReconcileFinishRequest(
    DateOnly StatementEndDate,
    decimal StatementEndingBalance,
    IReadOnlyList<Guid> ClearedEntryIds);

/// <summary>Request body for undoing a reconciliation (BG-237).</summary>
public sealed record ReconcileUndoRequest(DateOnly StatementEndDate);

/// <summary>
/// TD-069: bank reconciliation routes. The worksheet is a read-only GET; finishing is a POST
/// that writes one audit row and returns the reconciliation record. BG-237: the status GET
/// reads the statement period's newest marker so the screen can show the undo button, and the
/// undo POST writes the ReconciliationUndone row. All behind the launch-token lock; every
/// refusal is the server's plain sentence.
/// </summary>
public sealed class ReconcileEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<ReconcileAccount>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        // The worksheet lines: posted lines for the account up to the statement end date.
        // The screen computes the live difference locally; the finish POST is authoritative.
        app.MapGet("/api/reconcile/accounts/{accountId:guid}/lines", async (
            Guid accountId, DateOnly through,
            ReconcileAccount reconcile, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                var worksheet = await reconcile.ListWorksheetAsync(accountId, through, 0m, null, ct);
                return new
                {
                    lines = worksheet.Lines.Select(l => new
                    {
                        entryId = l.EntryId,
                        date = l.Date.ToString("yyyy-MM-dd"),
                        memo = l.Memo,
                        amount = l.Amount,
                    }),
                };
            }))
            .WithName("GetReconciliationWorksheet");

        // TD-104: what the lock confirm step warns about. It never blocks the lock.
        app.MapGet("/api/reconcile/unreconciled", async (
            DateOnly through, [FromServices] ILedgerStore ledger, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
                (await new ReconciliationSummary(ledger).UnreconciledAsync(through, ct))
                    .Select(a => new { code = a.Code, name = masker.Mask(a.Name) })
                    .ToList()))
            .WithName("GetUnreconciledAccounts");

        // Finish: refused unless the difference is exactly 0.00. Writes one audit row.
        app.MapPost("/api/reconcile/accounts/{accountId:guid}/finish", async (
            Guid accountId, ReconcileFinishRequest request,
            ReconcileAccount reconcile, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => reconcile.HandleAsync(
                new ReconcileAccountCommand(
                    accountId, request.StatementEndDate, request.StatementEndingBalance,
                    request.ClearedEntryIds, "local"), ct)))
            .WithName("FinishReconciliation");

        // BG-237: the status read — whether the statement period's newest marker is a finish —
        // so the screen shows the undo button exactly when the edit protection is up.
        app.MapGet("/api/reconcile/accounts/{accountId:guid}/status", async (
            Guid accountId, DateOnly through,
            ReconcileAccount reconcile, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => reconcile.GetStatusAsync(accountId, through, ct)))
            .WithName("GetReconciliationStatus");

        // BG-237: undo. Refused with a plain sentence when there is nothing to undo; like every
        // write it runs the period-lock guard first. Writes one ReconciliationUndone audit row.
        app.MapPost("/api/reconcile/accounts/{accountId:guid}/undo", async (
            Guid accountId, ReconcileUndoRequest request,
            ReconcileAccount reconcile, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => reconcile.UndoAsync(
                accountId, request.StatementEndDate, "local", ct)))
            .WithName("UndoReconciliation");
    }
}
