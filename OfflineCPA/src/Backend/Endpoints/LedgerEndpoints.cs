using Application.Interfaces;
using Application.Ledger;
using Application.Reconciliation;
using Domain.Ledger;

namespace Backend.Endpoints;

public static class LedgerEndpoints
{
    public static void MapLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        // Ledger endpoints: thin. Bind, call one use case, and answer every refusal through
        // the one error mapper (BG-157). No auth until a later prompt, so every ledger action
        // is attributed to the constant "local" user.
        const string LocalUserId = "local";

        app.MapPost("/api/ledger/entries", async (CreateEntryRequest request, CreateDraftEntry useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                // BG-157: the date is parsed here, not by JSON binding, so both yyyy-MM-dd
                // and M/d/yyyy are accepted and a bad date names the field.
                var date = AppDateParser.Parse(request.Date, "date");
                var lines = request.Lines.Select(l => DraftPostingLine.FromRequest(l.AccountId, l.Amount, l.Debit, l.Credit, l.Memo)).ToList();
                var id = await useCase.HandleAsync(new CreateDraftEntryCommand(date, request.Memo ?? string.Empty, request.PeriodId, lines, LocalUserId, request.Reference), ct);
                return new { id };
            }))
        .WithName("CreateLedgerEntry")
        .WithOpenApi();

        app.MapPost("/api/ledger/entries/{id:guid}/post", async (Guid id, PostEntry useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCase.HandleAsync(new PostEntryCommand(id, LocalUserId), ct);
                return new { id };
            }))
        .WithName("PostLedgerEntry")
        .WithOpenApi();

        // BG-237: the reconciled-period edit protection runs on the reverse route too, so an
        // entry dated in a reconciled period cannot be reversed until the reconciliation is undone.
        app.MapPost("/api/ledger/entries/{id:guid}/reverse", async (Guid id, ReverseEntryRequest request, ReverseEntry useCase, ReconcileAccount reconcile, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                var reversalDate = AppDateParser.Parse(request.ReversalDate, "reversal date");
                await reconcile.EnsureEntryEditableAsync(id, ct);
                var reversalId = await useCase.HandleAsync(new ReverseEntryCommand(id, reversalDate, request.Memo ?? string.Empty, LocalUserId), ct);
                return new { id = reversalId };
            }))
        .WithName("ReverseLedgerEntry")
        .WithOpenApi();

        app.MapPost("/api/ledger/periods/{id:guid}/lock", async (Guid id, LockPeriod useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCase.HandleAsync(new LockPeriodCommand(id, LocalUserId), ct);
                return new { id };
            }))
        .WithName("LockLedgerPeriod")
        .WithOpenApi();

        app.MapPost("/api/ledger/years/{year:int}/close", async (int year, CloseYearRequest? request, CloseYear useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                // BG-154: the screen sends AllowUnimportedPapers once each unimported paper was
                // added or left out on purpose; without it CloseYear refuses and names the papers.
                return await useCase.HandleAsync(new CloseYearCommand(year, LocalUserId, request?.AllowUnimportedPapers ?? false), ct);
            }))
        .WithName("CloseLedgerYear")
        .WithOpenApi();

        app.MapPost("/api/ledger/periods/{id:guid}/reopen", async (Guid id, ReopenPeriodRequest request, ReopenPeriod useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCase.HandleAsync(new ReopenPeriodCommand(id, request.Confirmation ?? string.Empty, LocalUserId, masker.Mask(request.Reason ?? string.Empty)), ct);
                return new { id };
            }))
        .WithName("ReopenLedgerPeriod")
        .WithOpenApi();

        app.MapPost("/api/ledger/years/{year:int}/reopen", async (int year, ReopenYearRequest request, ReopenYear useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                var result = await useCase.HandleAsync(new ReopenYearCommand(year, request.Phrase ?? string.Empty, LocalUserId, masker.Mask(request.Reason ?? string.Empty)), ct);
                return new { reopened = result.Reopened };
            }))
        .WithName("ReopenLedgerYear")
        .WithOpenApi();

        app.MapGet("/api/ledger/periods", async (ListPeriods useCase, CancellationToken ct)
            => Results.Ok(await useCase.HandleAsync(ct)))
        .WithName("GetLedgerPeriods")
        .WithOpenApi();

        app.MapGet("/api/ledger/audit", async (GetAuditLog useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            var rows = await useCase.HandleAsync(ct);
            // SQLite drops the kind; without the "Z" the screen would read the stored UTC time as local.
            return Results.Ok(rows.Select(r => r with
            {
                OccurredAtUtc = DateTime.SpecifyKind(r.OccurredAtUtc, DateTimeKind.Utc),
                Details = masker.Mask(r.Details),
            }));
        })
        .WithName("GetLedgerAudit")
        .WithOpenApi();

        app.MapGet("/api/ledger/balances", async (GetAccountBalances useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.HandleAsync(ct)))
        .WithName("GetLedgerBalances")
        .WithOpenApi();

        app.MapGet("/api/ledger/accounts", async (GetChartAccounts useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.HandleAsync(ct)))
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
