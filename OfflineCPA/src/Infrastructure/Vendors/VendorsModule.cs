using Application.Vendors;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Vendors;

public sealed class VendorsModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddScoped<IVendorStore, EfVendorStore>();
        services.AddScoped<IVendorPaymentStore, EfVendorPaymentStore>();
    }
}
