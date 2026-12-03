using Application.Papers.Ports;
using Infrastructure;
using Infrastructure.Papers.Readers;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Papers.Readers;

public class ReadersModuleTests
{
    [Fact]
    public void The_module_registers_one_reader_per_format()
    {
        var services = new ServiceCollection();
        new ReadersModule().Register(services);
        using var provider = services.BuildServiceProvider();

        var readers = provider.GetServices<IPaperReader>().ToList();

        Assert.Equal(6, readers.Count);
        Assert.IsType<PdfPaperReader>(readers.Single(r => r.SupportsExtension(".pdf")));
        Assert.IsType<DocxPaperReader>(readers.Single(r => r.SupportsExtension(".docx")));
        Assert.IsType<HtmlPaperReader>(readers.Single(r => r.SupportsExtension(".html")));
        Assert.IsType<HtmlPaperReader>(readers.Single(r => r.SupportsExtension(".htm")));
        Assert.IsType<TxtPaperReader>(readers.Single(r => r.SupportsExtension(".txt")));
        Assert.IsType<CsvPaperReader>(readers.Single(r => r.SupportsExtension(".csv")));
        Assert.IsType<OfxPaperReader>(readers.Single(r => r.SupportsExtension(".ofx")));
        Assert.IsType<OfxPaperReader>(readers.Single(r => r.SupportsExtension(".qfx")));
    }

    [Fact]
    public void The_module_scan_finds_the_readers_module()
    {
        var module = typeof(IAdapterModule).Assembly.GetTypes()
            .Single(t => t is { IsClass: true, IsAbstract: false }
                         && typeof(IAdapterModule).IsAssignableFrom(t)
                         && t.Namespace == "Infrastructure.Papers.Readers");

        Assert.Equal(typeof(ReadersModule), module);
    }
}
