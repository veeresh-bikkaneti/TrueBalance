using Application.Interfaces;
using Application.Ledger;
using Domain.Ledger;

namespace Backend.Endpoints;

public sealed record OpeningBalanceLineRequest(Guid AccountId, decimal Amount);

public sealed record PostOpeningBalancesRequest(List<OpeningBalanceLineRequest>? Lines);

/// <summary>One route for opening balances. The use case posts, or refuses before anything is written.</summary>
public sealed class OpeningBalanceEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<PostOpeningBalances>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        const string LocalUserId = "local";

        app.MapGet("/api/ledger/opening-balances", async (PostOpeningBalances useCase, CancellationToken ct) =>
            Results.Ok(new { lines = await useCase.CurrentAsync(ct) }))
        .WithName("CurrentOpeningBalances")
        .WithOpenApi();

        app.MapPost("/api/ledger/opening-balances", async (
            PostOpeningBalancesRequest request, PostOpeningBalances useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                var lines = (request.Lines ?? new List<OpeningBalanceLineRequest>())
                    .Select(l => new OpeningBalanceLine(l.AccountId, l.Amount))
                    .ToList();
                var posted = await useCase.HandleAsync(new PostOpeningBalancesCommand(lines, LocalUserId), ct);
                return Results.Ok(new { id = posted.EntryId, date = posted.EntryDate, reversedEntryId = posted.ReversedEntryId });
            }
            catch (LedgerRuleException ex)
            {
                return Results.BadRequest(new { error = masker.Mask(ex.Message) });
            }
        })
        .WithName("PostOpeningBalances")
        .WithOpenApi();
    }
}
