using Application.Papers.Headers;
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

    // A space in body text is about 3pt. Words this close are one cell, not two columns.
    private const double WordGapPoints = 6;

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
            var phraseLines = visualLines.Select(Phrases).ToList();
            var lineNumber = 0;
            foreach (var visualLine in visualLines)
            {
                lineNumber++;
                lines.Add(new PaperLine(string.Join(' ', visualLine.Select(word => word.Text)), pageNumber, lineNumber));
            }

            var table = BuildTable(phraseLines, pageNumber, continuing: tables.Count > 0);
            if (table is not null)
            {
                tables.Add(table);
            }
            else if (document.NumberOfPages > 1 && phraseLines.Any(HoldsMoney))
            {
                warnings.Add($"Page {pageNumber} was not read as a table. Check it against your paper.");
            }
        }

        tables = HeaderRows.JoinTables(tables, joinUnlabelled: true);

        if (wordCount == 0)
        {
            throw new PaperReadException("This PDF is a scan. Reading scans comes later.");
        }

        if (tables.Count == 0 && lines.Count > 0)
        {
            warnings.Add("No columns were found; the pages are listed as plain lines.");
        }

        if (tables.Any(t => !t.HeadersDetected))
        {
            warnings.Add("No header line was found on this page, so the columns are numbered.");
        }

        warnings.AddRange(HeaderRows.Warnings(tables));
        warnings.AddRange(HeaderRows.UnreadWarnings(tables, PaperValues.Checks));

        return new PaperDocument(PaperFormat.Pdf, lines, tables, warnings) { PageCount = document.NumberOfPages };
    }

    private static bool HoldsMoney(List<Phrase> line)
        => line.Any(p => PaperValues.IsDate(p.Text)) && line.Any(p => PaperValues.IsAmount(p.Text));

    private static PaperTable? BuildTable(List<List<Phrase>> visualLines, int pageNumber, bool continuing)
    {
        // Balance lines come out before the columns are measured, so they cannot shift the layout.
        var balances = new List<IReadOnlyList<PaperCell>>();
        var others = new List<List<Phrase>>();
        for (var i = 0; i < visualLines.Count; i++)
        {
            var text = string.Join(' ', visualLines[i].Select(phrase => phrase.Text));
            if (HeaderRows.IsBalanceLine(text)) balances.Add(new[] { new PaperCell(text, pageNumber, i + 1, 0) });
            else others.Add(visualLines[i]);
        }

        // A last page may hold one or two lines, so a page that carries a table on needs no minimum.
        var table = BuildGrid(others, pageNumber, continuing ? 1 : 3);
        if (table is null && continuing && balances.Count > 0)
        {
            table = new PaperTable(Array.Empty<string>(), Array.Empty<IReadOnlyList<PaperCell>>(), pageNumber)
            {
                HeadersDetected = false,
            };
        }

        return table is null ? null : table with { BalanceLines = balances };
    }

    private static PaperTable? BuildGrid(List<List<Phrase>> visualLines, int pageNumber, int minLines)
    {
        if (visualLines.Count < minLines)
        {
            return null;
        }

        var rows = Split(visualLines, pageNumber, firstLine: 1);
        if (rows is null)
        {
            return null;
        }

        // BG-214: a position table carries no header of its own, so the shared detector looks for the
        // printed header line inside the first lines of the table. When none is there the columns are
        // named Column 1..N, so a person can map by the sample value instead of being blocked.
        var detection = HeaderRows.Detect(rows, PaperValues.Checks);
        if (!detection.Found)
        {
            return HeaderRows.Unlabelled(rows, pageNumber);
        }

        var headerRow = detection.SourceRow;
        var labels = detection.Labels;

        // Title and address lines would add columns of their own, so the columns are measured again
        // from the header row down. A line with a date and an amount is never dropped this way.
        if (headerRow > 0 && !rows.Take(headerRow).Any(row => HeaderRows.HoldsMoneyLine(row, PaperValues.Checks))
            && Split(visualLines.Skip(headerRow).ToList(), pageNumber, headerRow + 1) is { } below)
        {
            labels = below[0].Select(c => c.Text.Trim()).ToList();
            rows = rows.Take(headerRow).Concat(below).ToList();
        }

        return HeaderRows.Cut(rows, headerRow, labels, pageNumber, PaperValues.Checks);
    }

    private sealed record Phrase(double Left, double Right, string Text);

    private static List<Phrase> Phrases(List<Word> line)
    {
        var phrases = new List<Phrase>();
        foreach (var word in line)
        {
            var box = word.BoundingBox;
            if (phrases.Count > 0 && box.Left - phrases[^1].Right <= WordGapPoints)
            {
                phrases[^1] = phrases[^1] with { Right = box.Right, Text = phrases[^1].Text + " " + word.Text };
            }
            else
            {
                phrases.Add(new Phrase(box.Left, box.Right, word.Text));
            }
        }

        return phrases;
    }

    /// <summary>Cells by x-position, or null when the lines make fewer than two columns.</summary>
    private static List<IReadOnlyList<PaperCell>>? Split(List<List<Phrase>> visualLines, int pageNumber, int firstLine)
    {
        var starts = visualLines.SelectMany(line => line)
            .Select(word => word.Left)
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

        return visualLines.Select((visualLine, index) => (IReadOnlyList<PaperCell>)Enumerable.Range(0, columns.Count)
            .Select(column => new PaperCell(
                string.Join(' ', visualLine
                    .Where(word => ColumnOf(word.Left, columns) == column)
                    .OrderBy(word => word.Left)
                    .Select(word => word.Text)),
                pageNumber, firstLine + index, column))
            .ToList()).ToList();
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
