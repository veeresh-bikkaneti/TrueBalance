using Application.Charts;
using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Endpoints;

public sealed record SetupBooksRequest(string Kind, int? TaxYear = null);

public sealed class BookEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<GetBookSettings>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/books/settings", async ([FromServices] GetBookSettings useCase, CancellationToken cancellationToken) =>
            Results.Ok(await useCase.ExecuteAsync(cancellationToken)))
            .WithName("GetBookSettings")
            .WithOpenApi();

        app.MapPost("/api/books/setup", async (SetupBooksRequest request, IChartOfAccountsSeeder seeder, IPiiMasker masker) =>
        {
            if (!seeder.SupportedKinds.Contains(request.Kind, StringComparer.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { error = masker.Mask($"Unknown books kind '{request.Kind}'. Supported kinds: {string.Join(", ", seeder.SupportedKinds)}.") });
            }

            try
            {
                var added = await seeder.SeedAsync(request.Kind, request.TaxYear);
                return Results.Ok(new { kind = request.Kind.Trim().ToLowerInvariant(), accountsAdded = added });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = masker.Mask(ex.Message) });
            }
        })
        .WithName("SetupBooks")
        .WithOpenApi();
    }
}
