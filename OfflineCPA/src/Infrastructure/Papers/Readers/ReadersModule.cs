using Application.Papers.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Papers.Readers;

/// <summary>Registers one offline, capped reader per paper format.</summary>
public sealed class ReadersModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<IPaperReader, PdfPaperReader>();
        services.AddSingleton<IPaperReader, DocxPaperReader>();
        services.AddSingleton<IPaperReader, HtmlPaperReader>();
        services.AddSingleton<IPaperReader, TxtPaperReader>();
        services.AddSingleton<IPaperReader, CsvPaperReader>();
        services.AddSingleton<IPaperReader, OfxPaperReader>();

        // The legacy import flow keeps working over the readers, one adapter per format.
        services.AddSingleton<Application.Interfaces.IStatementImporter>(
            new ReaderStatementImporter(new CsvPaperReader(), ".csv"));
        services.AddSingleton<Application.Interfaces.IStatementImporter>(
            new ReaderStatementImporter(new OfxPaperReader(), ".ofx"));
        services.AddSingleton<Application.Interfaces.IStatementImporter>(
            new ReaderStatementImporter(new OfxPaperReader(), ".qfx"));
        services.AddSingleton<Application.Interfaces.IStatementImporter>(
            new ReaderStatementImporter(new PdfPaperReader(), ".pdf"));
    }
}
