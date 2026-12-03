using Application.Papers;
using Application.Papers.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Papers.Kinds;

/// <summary>Registers the paper kinds. New kinds add one line here; the pipeline is untouched.</summary>
public sealed class KindsModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<IPaperKind, StatementKind>();
        services.AddSingleton<IPaperKind, ReceiptStubKind>();
        services.AddScoped<IPaperKindDestination, StatementImportDestination>();
    }
}
