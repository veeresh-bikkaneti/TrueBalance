using Application.Interfaces;
using Application.Ledger;
using Domain.Enums;
using Domain.Ledger;

namespace Backend.Endpoints;

public static class LedgerEndpoints
{
    public static void MapLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        // Ledger endpoints: thin. Bind, call one use case, map rule violations to 400.
        // No auth until a later prompt, so every ledger action is attributed to the constant "local" user.
        const string LocalUserId = "local";

        app.MapPost("/api/ledger/entries", async (CreateEntryRequest request, CreateDraftEntry useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                var lines = request.Lines.Select(l => new DraftPostingLine(l.AccountId, l.Amount, l.Memo)).ToList();
                var id = await useCase.HandleAsync(new CreateDraftEntryCommand(request.Date, request.Memo ?? string.Empty, request.PeriodId, lines, LocalUserId), ct);
                return Results.Ok(new { id });
            }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("CreateLedgerEntry")
        .WithOpenApi();

        app.MapPost("/api/ledger/entries/{id:guid}/post", async (Guid id, PostEntry useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                await useCase.HandleAsync(new PostEntryCommand(id, LocalUserId), ct);
                return Results.Ok(new { id });
            }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("PostLedgerEntry")
        .WithOpenApi();

        app.MapPost("/api/ledger/entries/{id:guid}/reverse", async (Guid id, ReverseEntryRequest request, ReverseEntry useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                var reversalId = await useCase.HandleAsync(new ReverseEntryCommand(id, request.ReversalDate, request.Memo ?? string.Empty, LocalUserId), ct);
                return Results.Ok(new { id = reversalId });
            }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("ReverseLedgerEntry")
        .WithOpenApi();

        app.MapPost("/api/ledger/periods/{id:guid}/lock", async (Guid id, LockPeriod useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                await useCase.HandleAsync(new LockPeriodCommand(id, LocalUserId), ct);
                return Results.Ok(new { id });
            }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("LockLedgerPeriod")
        .WithOpenApi();

        app.MapPost("/api/ledger/years/{year:int}/close", async (int year, CloseYear useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                var result = await useCase.HandleAsync(new CloseYearCommand(year, LocalUserId), ct);
                return Results.Ok(result);
            }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("CloseLedgerYear")
        .WithOpenApi();

        app.MapPost("/api/ledger/periods/{id:guid}/reopen", async (Guid id, ReopenPeriodRequest request, ReopenPeriod useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                await useCase.HandleAsync(new ReopenPeriodCommand(id, request.Confirmation ?? string.Empty, LocalUserId), ct);
                return Results.Ok(new { id });
            }
            catch (PeriodReopenConflictException ex) { return Results.Conflict(new { error = masker.Mask(ex.Message) }); }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("ReopenLedgerPeriod")
        .WithOpenApi();

        app.MapGet("/api/ledger/periods", async (ILedgerStore store, CancellationToken ct) =>
        {
            var periods = await store.ListPeriodsAsync(ct);
            return Results.Ok(periods.Select(p => new PeriodView(p.Id, p.Name, p.StartDate, p.EndDate, p.IsLocked)));
        })
        .WithName("GetLedgerPeriods")
        .WithOpenApi();

        // shortcut: newest 500 rows, the screen filters this page by date and action.
        app.MapGet("/api/ledger/audit", async (ILedgerStore store, IPiiMasker masker, CancellationToken ct) =>
        {
            var rows = await store.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 500, ct);
            return Results.Ok(rows.Select(r => new AuditLogRow(r.OccurredAtUtc, r.Action.ToString(), masker.Mask(r.Details))));
        })
        .WithName("GetLedgerAudit")
        .WithOpenApi();

        app.MapGet("/api/ledger/balances", async (GetAccountBalances useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try { return Results.Ok(await useCase.HandleAsync(ct)); }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("GetLedgerBalances")
        .WithOpenApi();

        app.MapGet("/api/ledger/accounts", async (GetChartAccounts useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try { return Results.Ok(await useCase.HandleAsync(ct)); }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("GetChartAccounts")
        .WithOpenApi();
    }
}

public sealed record PeriodView(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, bool IsLocked);

public sealed record AuditLogRow(DateTime OccurredAtUtc, string Action, string Details);
