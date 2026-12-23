using Application.Interfaces;
using Application.Reconciliation;
using Domain.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>Request body for finishing a reconciliation.</summary>
public sealed record ReconcileFinishRequest(
    DateOnly StatementEndDate,
    decimal StatementEndingBalance,
    IReadOnlyList<Guid> ClearedEntryIds);

/// <summary>
/// TD-069: bank reconciliation routes. The worksheet is a read-only GET; finishing is a POST
/// that writes one audit row and returns the reconciliation record. All behind the launch-token
/// lock; every refusal is the server's plain sentence.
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

        // Finish: refused unless the difference is exactly 0.00. Writes one audit row.
        app.MapPost("/api/reconcile/accounts/{accountId:guid}/finish", async (
            Guid accountId, ReconcileFinishRequest request,
            ReconcileAccount reconcile, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => reconcile.HandleAsync(
                new ReconcileAccountCommand(
                    accountId, request.StatementEndDate, request.StatementEndingBalance,
                    request.ClearedEntryIds, "local"), ct)))
            .WithName("FinishReconciliation");
    }
}
