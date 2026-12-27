using Application.Backups;
using Application.Support;

namespace Backend.Endpoints;

/// <summary>"Save a support file". No screen calls it yet; the button waits for an approved mockup.</summary>
public sealed class SupportEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<Func<IBooksSummaryStore>>(sp => () => sp.GetRequiredService<IBooksSummaryStore>());
        services.AddScoped<SaveSupportFile>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/support/file", (SaveSupportFile useCase, CancellationToken ct) => useCase.HandleAsync(ct))
            .WithName("SaveSupportFile");
    }
}
