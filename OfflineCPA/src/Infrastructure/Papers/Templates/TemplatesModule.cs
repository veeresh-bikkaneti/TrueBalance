using Application.Papers.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Papers.Templates;

public sealed class TemplatesModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddScoped<IPaperTemplateStore, EfPaperTemplateStore>();
        services.AddScoped<IPaperStore, EfPaperStore>();
    }
}
