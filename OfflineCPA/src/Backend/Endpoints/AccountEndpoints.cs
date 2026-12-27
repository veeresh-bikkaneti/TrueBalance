using Application.Charts;
using Application.Interfaces;
using Application.Ledger;
using Domain.Ledger;

namespace Backend.Endpoints;

public sealed record AccountKindRequest(string? Kind);

/// <summary>Adding an account, and the tax lines it may use. Listing accounts stays with the ledger routes.</summary>
public sealed class AccountEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<AddAccount>();
        services.AddScoped<ListAccountKinds>();
        services.AddScoped<SetAccountKind>();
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

        app.MapPost("/api/ledger/accounts", async (AddAccountCommand request, AddAccount useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.HandleAsync(request, ct)))
        .WithName("AddAccount")
        .WithOpenApi();

        app.MapGet("/api/ledger/account-kinds", async (ListAccountKinds useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.HandleAsync(ct)))
        .WithName("ListAccountKinds");

        app.MapPut("/api/ledger/accounts/{accountId:guid}/kind",
            async (Guid accountId, AccountKindRequest request, SetAccountKind useCase, IPiiMasker masker, CancellationToken ct)
                => await ApiErrors.RunAsync(masker, async () =>
                {
                    await useCase.HandleAsync(accountId, request.Kind, ct);
                    return new { saved = accountId };
                }))
        .WithName("SetAccountKind");
    }
}
