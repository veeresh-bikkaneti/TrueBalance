using Application.Papers;
using Application.Papers.Ports;
using Microsoft.Extensions.DependencyInjection;
using Infrastructure.Papers.Kinds.Expense;
using Infrastructure.Papers.Kinds.Receipt;
using Infrastructure.Papers.Kinds.Trip;

namespace Infrastructure.Papers.Kinds;

/// <summary>Registers every paper kind and every kind destination. New kinds add one line here.</summary>
public sealed class KindsModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<IPaperKind, StatementKind>();
        services.AddSingleton<IPaperKind, TripLogKind>();
        services.AddSingleton<IPaperKind, ExpenseReportKind>();
        services.AddSingleton<IPaperKind, ReceiptKind>();
        services.AddSingleton<IPaperKind, Tax.W2Kind>();
        services.AddSingleton<IPaperKind, Tax.W9Kind>();
        services.AddScoped<IPaperKindDestination, StatementImportDestination>();
        services.AddScoped<IPaperKindDestination, TripDestination>();
        services.AddScoped<IPaperKindDestination, ExpenseDestination>();
        services.AddScoped<IPaperKindDestination, ReceiptDestination>();
    }
}
