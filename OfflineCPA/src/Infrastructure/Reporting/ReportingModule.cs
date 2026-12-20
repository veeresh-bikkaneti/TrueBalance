using Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Reporting;

public sealed class ReportingModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddScoped<IReportExporter, ReportFileExporter>();
        services.AddScoped<ICpaPacketExporter, CpaPacketExporter>();
        services.AddScoped<IExportFileWriter, ExportFileWriter>();
    }
}
