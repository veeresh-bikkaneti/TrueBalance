using Application.Interfaces;
using Application.Ledger;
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
                var id = await useCase.HandleAsync(new CreateDraftEntryCommand(request.Date, request.Memo ?? string.Empty, request.PeriodId, lines, LocalUserId, request.Reference), ct);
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

        app.MapPost("/api/ledger/years/{year:int}/reopen", async (int year, ReopenYearRequest request, ReopenYear useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                var result = await useCase.HandleAsync(new ReopenYearCommand(year, request.Phrase ?? string.Empty, LocalUserId), ct);
                return Results.Ok(new { reopened = result.Reopened });
            }
            catch (YearReopenConflictException ex) { return Results.Conflict(new { error = masker.Mask(ex.Message) }); }
            catch (LedgerRuleException ex) { return Results.BadRequest(new { error = masker.Mask(ex.Message) }); }
        })
        .WithName("ReopenLedgerYear")
        .WithOpenApi();

        app.MapGet("/api/ledger/periods", async (ListPeriods useCase, CancellationToken ct) =>
            Results.Ok(await useCase.HandleAsync(ct)))
        .WithName("GetLedgerPeriods")
        .WithOpenApi();

        app.MapGet("/api/ledger/audit", async (GetAuditLog useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            var rows = await useCase.HandleAsync(ct);
            return Results.Ok(rows.Select(r => r with { Details = masker.Mask(r.Details) }));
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

        app.MapGet("/api/ledger/accounts/{accountId:guid}/register", async (
            Guid accountId, DateOnly? from, DateOnly? to, ILedgerStore store, CancellationToken ct) =>
        {
            var register = await new GetAccountRegister(store).HandleAsync(accountId, from, to, ct);
            return register is null
                ? Results.NotFound(new { error = "That account is not in the chart." })
                : Results.Ok(register);
        })
        .WithName("GetAccountRegister")
        .WithOpenApi();

        app.MapGet("/api/ledger/entries/search", async (
            DateOnly? from, DateOnly? to, decimal? amount, string? memo, string? reference, string? text, Guid? accountId,
            ILedgerStore store, CancellationToken ct) =>
        {
            var hits = await new SearchJournalEntries(store).HandleAsync(
                new JournalSearch(from, to, amount, memo, reference, text, accountId), ct);
            return Results.Ok(hits);
        })
        .WithName("SearchLedgerEntries")
        .WithOpenApi();
    }
}
