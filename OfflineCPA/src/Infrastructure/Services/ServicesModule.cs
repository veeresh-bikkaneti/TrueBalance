using Application.Charts;
using Application.Interfaces;
using Infrastructure.TaxMaps;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Services;

public sealed class ServicesModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ITaxMapCatalog>(new JsonTaxMapCatalog(Path.Combine(AppContext.BaseDirectory, "tax-maps")));
        services.AddScoped<GetActiveTaxMap>();
        services.AddScoped<IChartOfAccountsSeeder, JsonChartOfAccountsSeeder>();
    }
}
