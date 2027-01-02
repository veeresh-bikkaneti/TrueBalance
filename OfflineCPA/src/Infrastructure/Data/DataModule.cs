using Application.Interfaces;
using Application.Ledger;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Data;

public sealed class DataModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddScoped<ILedgerStore, EfLedgerStore>();
        services.AddScoped<IImportStore, EfImportStore>();
        services.AddScoped<IBookSettingsStore, EfBookSettingsStore>();
        services.AddScoped<IChartAccountCounter, EfChartAccountCounter>();
        services.AddScoped<IMileageLogStore, EfMileageLogStore>();
        services.AddScoped<IVehicleAnswersStore, EfVehicleAnswersStore>();
        services.AddScoped<ICostOfGoodsStore, EfCostOfGoodsStore>();
        services.AddScoped<IExpenseStore, EfExpenseStore>();
        services.AddScoped<IPayrollStore, EfPayrollStore>();
        services.AddScoped<IChartStore, EfChartStore>();
        services.AddScoped<IBookLinkStore, EfBookLinkStore>();
        services.AddScoped<IRecurringStore, EfRecurringStore>();
        services.AddScoped<ITaxPaymentStore, EfTaxPaymentStore>();
        services.AddScoped<IShareholderStore, EfShareholderStore>();
    }
}
