using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Enums;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// PDF papers. Words are grouped into visual lines by height, then columns are
/// guessed from the words' x-positions. A PDF with no text layer is a scan and
/// stops with a fixed sentence. Cap: 50 pages.
/// </summary>
public sealed class PdfPaperReader : IPaperReader
{
    private const int MaxPages = 50;
    private const double ColumnGapPoints = 12;

    public bool SupportsExtension(string extension)
        => extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    public async Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        if (!SupportsExtension(extension))
        {
            throw new PaperReadException("Only .pdf is read by this reader.");
        }

        using var timeout = PaperReaderGuard.LinkedTimeout(cancellationToken);
        var bytes = await PaperReaderGuard.ReadCappedAsync(content, timeout.Token);
        PaperReaderGuard.RequireFirstBytes(bytes, "%PDF-"u8.ToArray(),
            "The file does not start like a PDF, so it was refused.");
        return await Task.Run(() => Read(bytes, timeout.Token), timeout.Token);
    }

    private static PaperDocument Read(byte[] bytes, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(stream);
        if (document.NumberOfPages > MaxPages)
        {
            throw new PaperReadException("Page 51 and beyond are not read; the cap is 50 pages.");
        }

        var lines = new List<PaperLine>();
        var tables = new List<PaperTable>();
        var warnings = new List<string>();
        var wordCount = 0;
        for (var pageNumber = 1; pageNumber <= document.NumberOfPages; pageNumber++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = document.GetPage(pageNumber);
            var visualLines = page.GetWords()
                .GroupBy(word => Math.Round(word.BoundingBox.Bottom))
                .OrderByDescending(group => group.Key)
                .Select(group => group.OrderBy(word => word.BoundingBox.Left).ToList())
                .ToList();
            wordCount += visualLines.SelectMany(line => line).Count();
            var lineNumber = 0;
            foreach (var visualLine in visualLines)
            {
                lineNumber++;
                lines.Add(new PaperLine(string.Join(' ', visualLine.Select(word => word.Text)), pageNumber, lineNumber));
            }

            var table = BuildTable(visualLines, pageNumber);
            if (table is not null)
            {
                tables.Add(table);
            }
        }

        if (wordCount == 0)
        {
            throw new PaperReadException("This PDF is a scan. Reading scans comes later.");
        }

        if (tables.Count == 0 && lines.Count > 0)
        {
            warnings.Add("No columns were found; the pages are listed as plain lines.");
        }

        return new PaperDocument(PaperFormat.Pdf, lines, tables, warnings) { PageCount = document.NumberOfPages };
    }

    private static PaperTable? BuildTable(List<List<Word>> visualLines, int pageNumber)
    {
        if (visualLines.Count < 3)
        {
            return null;
        }

        var starts = visualLines.SelectMany(line => line)
            .Select(word => word.BoundingBox.Left)
            .Distinct()
            .OrderBy(x => x)
            .ToList();
        var columns = new List<double> { starts[0] };
        foreach (var x in starts.Skip(1))
        {
            if (x - columns[^1] > ColumnGapPoints)
            {
                columns.Add(x);
            }
        }

        if (columns.Count < 2)
        {
            return null;
        }

        var rows = new List<IReadOnlyList<PaperCell>>();
        var lineNumber = 0;
        foreach (var visualLine in visualLines)
        {
            lineNumber++;
            var cells = new List<PaperCell>(columns.Count);
            for (var column = 0; column < columns.Count; column++)
            {
                var text = string.Join(' ', visualLine
                    .Where(word => ColumnOf(word.BoundingBox.Left, columns) == column)
                    .OrderBy(word => word.BoundingBox.Left)
                    .Select(word => word.Text));
                cells.Add(new PaperCell(text, pageNumber, lineNumber, column));
            }

            rows.Add(cells);
        }

        return new PaperTable(Array.Empty<string>(), rows, pageNumber);
    }

    private static int ColumnOf(double left, List<double> columns)
    {
        var index = 0;
        for (var i = 0; i < columns.Count; i++)
        {
            if (left >= columns[i] - ColumnGapPoints / 2)
            {
                index = i;
            }
        }

        return index;
    }
}
