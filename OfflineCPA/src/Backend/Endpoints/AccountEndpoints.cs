using Application.Interfaces;
using Application.Ledger;
using Domain.Ledger;

namespace Backend.Endpoints;

/// <summary>One route for adding an account. Listing stays with the ledger routes.</summary>
public sealed class AccountEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services) => services.AddScoped<AddAccount>();

    public void Map(IEndpointRouteBuilder app)
    {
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
