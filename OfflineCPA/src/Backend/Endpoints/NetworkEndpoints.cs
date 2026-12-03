using Application.Networking;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>Read-only list of every network attempt the gate has recorded. Host only, never a path or full URL.</summary>
public sealed class NetworkEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<GetNetworkAttempts>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/network/attempts", async (int? take, GetNetworkAttempts query, CancellationToken ct) =>
            {
                var result = await query.HandleAsync(take, ct);
                return Results.Ok(new
                {
                    attempts = result.Attempts.Select(a => new
                    {
                        occurredAtUtc = a.OccurredAtUtc,
                        adapter = a.Adapter,
                        host = a.Host,
                        result = a.Allowed ? "allowed" : "blocked"
                    }),
                    blocked = result.Blocked,
                    allowed = result.Allowed
                });
            })
            .WithName("GetNetworkAttempts")
            .WithOpenApi();
    }
}
