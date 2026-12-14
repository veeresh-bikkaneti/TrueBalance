using Application.Charts;
using Application.Interfaces;
using Application.Ledger;
using Domain.Ledger;

namespace Backend.Endpoints;

/// <summary>Adding an account, and the tax lines it may use. Listing accounts stays with the ledger routes.</summary>
public sealed class AccountEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<AddAccount>();
        services.AddScoped<GetActiveTaxMap>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ledger/tax-lines", async (GetActiveTaxMap taxMap, CancellationToken ct) =>
        {
            var map = await taxMap.ExecuteAsync(ct);
            return Results.Ok(map is null
                ? []
                : map.LineIds.Order().Select(id => new { id, label = map.LineLabels.GetValueOrDefault(id, id) }).ToArray());
        })
        .WithName("ListTaxLines")
        .WithOpenApi();

        app.MapPost("/api/ledger/accounts", async (AddAccountCommand request, AddAccount useCase, IPiiMasker masker, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await useCase.HandleAsync(request, ct));
            }
            catch (LedgerRuleException ex)
            {
                return Results.BadRequest(new { error = masker.Mask(ex.Message) });
            }
        })
        .WithName("AddAccount")
        .WithOpenApi();
    }
}
