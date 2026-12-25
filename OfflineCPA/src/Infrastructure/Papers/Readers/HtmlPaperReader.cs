using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Io;

using Application.Papers.Headers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Enums;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// Saved web pages (.html/.htm). The page is parsed with a configuration that
/// has no loader, so no script, style, image, frame or link is ever fetched or
/// run. Tables become tables; visible text becomes lines.
/// </summary>
public sealed class HtmlPaperReader : IPaperReader
{
    public bool SupportsExtension(string extension)
        => extension.Equals(".html", StringComparison.OrdinalIgnoreCase)
           || extension.Equals(".htm", StringComparison.OrdinalIgnoreCase);

    public async Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        if (!SupportsExtension(extension))
        {
            throw new PaperReadException("Only .html and .htm are read by this reader.");
        }

        using var timeout = PaperReaderGuard.LinkedTimeout(cancellationToken);
        var bytes = await PaperReaderGuard.ReadCappedAsync(content, timeout.Token);
        PaperReaderGuard.RequireNotBinary(bytes, "The file does not start like a web page, so it was refused.");
        var text = PaperReaderGuard.ReadText(bytes);
        // Configuration.Default has no loader, so nothing can be fetched.
        return Parse(text, Configuration.Default, timeout.Token);
    }

    /// <summary>
    /// Parses with the given configuration after removing every loader from it,
    /// so no script, style, image, frame or link is ever fetched or run, even if
    /// the caller's configuration carries one. The reader itself passes
    /// <see cref="Configuration.Default"/>, which has no loader at all.
    /// </summary>
    internal static PaperDocument Parse(string html, IConfiguration configuration, CancellationToken cancellationToken)
    {
        var offline = configuration
            .Without<ILoader>()
            .Without<IResourceLoader>()
            .Without<IDocumentLoader>();
        var context = BrowsingContext.New(offline);
        var parser = new HtmlParser(new HtmlParserOptions(), context);
        var document = parser.ParseDocument(html);
        return Build(document, cancellationToken);
    }

    private static PaperDocument Build(IDocument document, CancellationToken cancellationToken)
    {
        var tables = new List<PaperTable>();
        foreach (var table in document.QuerySelectorAll("table"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            tables.Add(ReadTable(table));
        }

        var lines = new List<PaperLine>();
        var body = document.Body;
        if (body is not null)
        {
            var lineNumber = 0;
            var firstTable = document.QuerySelector("table");
            var linesAboveTable = 0;
            foreach (var element in body.QuerySelectorAll("h1,h2,h3,h4,h5,h6,p,li,pre,blockquote"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (element.Ancestors().OfType<IElement>().Any(a =>
                        a.LocalName is "table" or "script" or "style" or "noscript" or "template"))
                {
                    continue;
                }

                var text = Normalize(element.TextContent);
                if (text.Length == 0)
                {
                    continue;
                }

                lineNumber++;
                lines.Add(new PaperLine(text, 1, lineNumber));
                if (firstTable?.CompareDocumentPosition(element).HasFlag(DocumentPositions.Preceding) == true)
                {
                    linesAboveTable++;
                }
            }

            // Only the paragraphs: the fallback below reads the table text again.
            tables = HeaderRows.WithOutsideLines(HeaderRows.JoinTables(tables), lines, linesAboveTable, PaperValues.Checks);
            if (lines.Count == 0)
            {
                foreach (var raw in body.TextContent.Split('\n'))
                {
                    var text = Normalize(raw);
                    if (text.Length == 0)
                    {
                        continue;
                    }

                    lineNumber++;
                    lines.Add(new PaperLine(text, 1, lineNumber));
                }
            }
        }

        var warnings = HeaderRows.Warnings(tables).Concat(HeaderRows.UnreadWarnings(tables, PaperValues.Checks)).ToList();
        return new PaperDocument(PaperFormat.Html, lines, tables, warnings) { PageCount = 1 };
    }

    private static PaperTable ReadTable(IElement table)
    {
        var rowElements = table.QuerySelectorAll("tr").ToList();
        var rows = new List<IReadOnlyList<PaperCell>>();
        for (var i = 0; i < rowElements.Count; i++)
        {
            var cells = rowElements[i].QuerySelectorAll("th,td")
                .Select((cell, column) => new PaperCell(Normalize(cell.TextContent), 1, i + 1, column))
                .ToList();
            rows.Add(cells);
        }

        return HeaderRows.ToTable(rows, 1, PaperValues.Checks);
    }

    private static string Normalize(string text)
        => string.Join(' ', text.Split((string?)null, StringSplitOptions.RemoveEmptyEntries));
}
