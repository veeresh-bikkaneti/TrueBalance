using System.IO.Compression;

using Application.Papers.Headers;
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

        var hasMainPart = zip.Entries.Any(e => e.FullName == MainPartName);
        if (!hasMainPart)
        {
            throw new PaperReadException("The file is a zip without a Word document part, so it was refused.");
        }

        CountDecompressedBytes(bytes);
    }

    /// <summary>
    /// Counts the bytes actually decompressed from every entry. The declared
    /// sizes in the headers cannot be trusted: a crafted zip understates them,
    /// and ZipArchiveEntry.Open() stops at the declared size, so each entry's
    /// raw compressed data is inflated here and counted for real.
    /// </summary>
    private static void CountDecompressedBytes(byte[] bytes)
    {
        var eocd = FindEndOfCentralDirectory(bytes);
        var count = ReadUInt16(bytes, eocd + 10);
        var position = ReadInt32(bytes, eocd + 16);
        var buffer = new byte[8192];
        long total = 0;
        for (var n = 0; n < count; n++)
        {
            var method = ReadUInt16(bytes, position + 10);
            var compressedSize = ReadInt64(bytes, position + 20);
            var nameLength = ReadUInt16(bytes, position + 28);
            var extraLength = ReadUInt16(bytes, position + 30);
            var commentLength = ReadUInt16(bytes, position + 32);
            var localOffset = ReadInt32(bytes, position + 42);
            var dataOffset = localOffset + 30 + ReadUInt16(bytes, localOffset + 26) + ReadUInt16(bytes, localOffset + 28);
            if (dataOffset < 0 || dataOffset + compressedSize > bytes.Length)
            {
                throw new PaperReadException("The file's zip is malformed, so it was refused.");
            }

            if (method == 0)
            {
                total += compressedSize;
            }
            else if (method == 8)
            {
                using var raw = new MemoryStream(bytes, dataOffset, (int)compressedSize, writable: false);
                using var inflater = new DeflateStream(raw, CompressionMode.Decompress);
                int read;
                while ((read = inflater.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > MaxZipUncompressedBytes)
                    {
                        throw new PaperReadException("The file's zip holds more than 50 MB uncompressed, so it was refused.");
                    }
                }
            }
            else
            {
                throw new PaperReadException("The file's zip uses an unsupported compression method, so it was refused.");
            }

            if (total > MaxZipUncompressedBytes)
            {
                throw new PaperReadException("The file's zip holds more than 50 MB uncompressed, so it was refused.");
            }

            position += 46 + nameLength + extraLength + commentLength;
        }
    }

    private static int FindEndOfCentralDirectory(byte[] bytes)
    {
        for (var i = bytes.Length - 22; i >= 0; i--)
        {
            if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x05 && bytes[i + 3] == 0x06)
            {
                return i;
            }
        }

        throw new PaperReadException("The file's zip is malformed, so it was refused.");
    }

    private static ushort ReadUInt16(byte[] bytes, int offset)
        => offset >= 0 && offset + 2 <= bytes.Length ? BitConverter.ToUInt16(bytes, offset) : (ushort)0;

    private static int ReadInt32(byte[] bytes, int offset)
        => offset >= 0 && offset + 4 <= bytes.Length ? BitConverter.ToInt32(bytes, offset) : -1;

    private static long ReadInt64(byte[] bytes, int offset)
        => offset >= 0 && offset + 4 <= bytes.Length ? BitConverter.ToUInt32(bytes, offset) : -1;

    private static PaperDocument Read(byte[] bytes, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var document = WordprocessingDocument.Open(stream, isEditable: false);
        var body = document.MainDocumentPart?.Document?.Body
            ?? throw new PaperReadException("The document part could not be read.");

        var lines = new List<PaperLine>();
        var tables = new List<PaperTable>();
        var lineNumber = 0;
        int? linesAboveTable = null;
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
                    linesAboveTable ??= lines.Count;
                    tables.Add(ReadTable(table, cancellationToken));
                    break;
            }
        }

        tables = HeaderRows.WithOutsideLines(HeaderRows.JoinTables(tables), lines, linesAboveTable ?? 0, PaperValues.Checks);
        var warnings = HeaderRows.Warnings(tables).Concat(HeaderRows.UnreadWarnings(tables, PaperValues.Checks)).ToList();
        return new PaperDocument(PaperFormat.Word, lines, tables, warnings) { PageCount = 1 };
    }

    private static PaperTable ReadTable(Table table, CancellationToken cancellationToken)
    {
        var rowElements = table.Elements<TableRow>().ToList();
        var rows = new List<IReadOnlyList<PaperCell>>();
        for (var i = 0; i < rowElements.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cells = rowElements[i].Elements<TableCell>()
                .Select((cell, column) => new PaperCell(cell.InnerText.Trim(), 1, i + 1, column))
                .ToList();
            rows.Add(cells);
        }

        return HeaderRows.ToTable(rows, 1, PaperValues.Checks);
    }
}
