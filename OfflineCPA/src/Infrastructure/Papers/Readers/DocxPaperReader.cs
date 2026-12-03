using System.IO.Compression;

using Application.Papers.Model;
using Application.Papers.Ports;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Domain.Enums;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// Word .docx papers. Only the main document part is read: paragraphs become
/// lines, tables become tables. External relationships are never followed.
/// Before the package is opened, its zip is checked: at most 200 entries and
/// 50 MB uncompressed in total, so a zip bomb is refused. .doc and .docm are
/// refused.
/// </summary>
public sealed class DocxPaperReader : IPaperReader
{
    private const int MaxZipEntries = 200;
    private const long MaxZipUncompressedBytes = 50L * 1024 * 1024;
    private const string MainPartName = "word/document.xml";

    public bool SupportsExtension(string extension)
        => extension.Equals(".docx", StringComparison.OrdinalIgnoreCase);

    public async Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        if (extension.Equals(".docm", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".doc", StringComparison.OrdinalIgnoreCase))
        {
            throw new PaperReadException("Only .docx is read; .doc and .docm are refused.");
        }

        if (!SupportsExtension(extension))
        {
            throw new PaperReadException("Only .docx is read by this reader.");
        }

        using var timeout = PaperReaderGuard.LinkedTimeout(cancellationToken);
        var bytes = await PaperReaderGuard.ReadCappedAsync(content, timeout.Token);
        PaperReaderGuard.RequireFirstBytes(bytes, new byte[] { 0x50, 0x4B, 0x03, 0x04 },
            "The file does not start like a .docx, so it was refused.");
        CheckZip(bytes);
        return Read(bytes, timeout.Token);
    }

    private static void CheckZip(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        if (zip.Entries.Count > MaxZipEntries)
        {
            throw new PaperReadException("The file's zip holds more than 200 entries, so it was refused.");
        }

        long uncompressed = 0;
        var hasMainPart = false;
        foreach (var entry in zip.Entries)
        {
            uncompressed += entry.Length;
            if (uncompressed > MaxZipUncompressedBytes)
            {
                throw new PaperReadException("The file's zip holds more than 50 MB uncompressed, so it was refused.");
            }

            if (entry.FullName == MainPartName)
            {
                hasMainPart = true;
            }
        }

        if (!hasMainPart)
        {
            throw new PaperReadException("The file is a zip without a Word document part, so it was refused.");
        }
    }

    private static PaperDocument Read(byte[] bytes, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var document = WordprocessingDocument.Open(stream, isEditable: false);
        var body = document.MainDocumentPart?.Document?.Body
            ?? throw new PaperReadException("The document part could not be read.");

        var lines = new List<PaperLine>();
        var tables = new List<PaperTable>();
        var lineNumber = 0;
        foreach (var element in body.ChildElements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (element)
            {
                case Paragraph paragraph:
                    var text = paragraph.InnerText.Trim();
                    if (text.Length > 0)
                    {
                        lineNumber++;
                        lines.Add(new PaperLine(text, 1, lineNumber));
                    }

                    break;
                case Table table:
                    tables.Add(ReadTable(table, cancellationToken));
                    break;
            }
        }

        return new PaperDocument(PaperFormat.Word, lines, tables, Array.Empty<string>()) { PageCount = 1 };
    }

    private static PaperTable ReadTable(Table table, CancellationToken cancellationToken)
    {
        var rowElements = table.Elements<TableRow>().ToList();
        var rows = new List<IReadOnlyList<PaperCell>>();
        List<string> headers = new();
        for (var i = 0; i < rowElements.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cells = rowElements[i].Elements<TableCell>()
                .Select((cell, column) => new PaperCell(cell.InnerText.Trim(), 1, i + 1, column))
                .ToList();
            if (i == 0 && rowElements.Count > 1)
            {
                headers = cells.Select(cell => cell.Text).ToList();
            }
            else
            {
                rows.Add(cells);
            }
        }

        return new PaperTable(headers, rows, 1);
    }
}
