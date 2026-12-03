using System.Text;
using AngleSharp;
using AngleSharp.Io;
using Application.Papers.Ports;
using Domain.Enums;
using Infrastructure.Papers.Readers;

namespace TrueBalance.Tests.Papers.Readers;

public class HtmlPaperReaderTests
{
    private readonly HtmlPaperReader _reader = new();

    private const string Page = """
        <!DOCTYPE html>
        <html><head><title>Statement</title>
        <script>alert('never run')</script>
        <link rel="stylesheet" href="https://example.test/style.css">
        <style>body { color: red }</style>
        </head>
        <body>
        <h1>Bank statement</h1>
        <p>Statement period January</p>
        <img src="https://example.test/logo.png">
        <table>
          <tr><th>Date</th><th>Description</th><th>Amount</th></tr>
          <tr><td>2026-01-02</td><td>COFFEE</td><td>-4.50</td></tr>
          <tr><td>2026-01-03</td><td>PAY</td><td>1200.00</td></tr>
        </table>
        <p>End of statement</p>
        </body></html>
        """;

    [Fact]
    public void Supports_html_and_htm()
    {
        Assert.True(_reader.SupportsExtension(".html"));
        Assert.True(_reader.SupportsExtension(".htm"));
        Assert.False(_reader.SupportsExtension(".pdf"));
    }

    [Fact]
    public async Task ReadAsync_yields_the_table_and_the_visible_text()
    {
        var document = await ReaderTestHost.ReadAsync(_reader, Encoding.UTF8.GetBytes(Page), ".html");

        Assert.Equal(PaperFormat.Html, document.Format);
        var table = Assert.Single(document.Tables);
        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("COFFEE", table.Rows[0][1].Text);
        Assert.Equal(2, table.Rows[0][0].Row); // the header row is row 1
        Assert.Equal(2, table.Rows[0][2].Column);

        Assert.Contains(document.Lines, line => line.Text == "Bank statement");
        Assert.Contains(document.Lines, line => line.Text == "Statement period January");
        Assert.Contains(document.Lines, line => line.Text == "End of statement");
        Assert.DoesNotContain(document.Lines, line => line.Text.Contains("never run"));
        Assert.DoesNotContain(document.Lines, line => line.Text.Contains("color: red"));
    }

    [Fact]
    public void Parse_with_a_loader_that_fails_on_any_request_still_loads_nothing()
    {
        var loader = new FailingLoader();
        var configuration = Configuration.Default
            .With<IResourceLoader>(_ => loader)
            .With<IDocumentLoader>(_ => loader);

        var document = HtmlPaperReader.Parse(Page, configuration, CancellationToken.None);

        Assert.Equal(0, loader.Calls);
        Assert.Single(document.Tables);
        Assert.Contains(document.Lines, line => line.Text == "Bank statement");
    }

    [Fact]
    public async Task Renamed_binary_is_refused_by_first_bytes()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakePdf.NoTextLayer(), ".html");
        Assert.Equal("The file does not start like a web page, so it was refused.", exception.Message);
    }

    /// <summary>Counts every request and fails the test if any is made.</summary>
    private sealed class FailingLoader : IResourceLoader, IDocumentLoader
    {
        public int Calls;

        public IDownload FetchAsync(ResourceRequest request)
        {
            Calls++;
            throw new InvalidOperationException("A network request was attempted.");
        }

        public IDownload FetchAsync(DocumentRequest request)
        {
            Calls++;
            throw new InvalidOperationException("A network request was attempted.");
        }

        public IEnumerable<IDownload> GetDownloads() => Array.Empty<IDownload>();
    }
}
