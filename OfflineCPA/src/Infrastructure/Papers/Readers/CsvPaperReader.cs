using System.Text;

using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Enums;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// Comma-separated papers with RFC 4180 style quoting, moved from the old CSV
/// statement importer. One table; the header row is detected, not assumed.
/// </summary>
public sealed class CsvPaperReader : IPaperReader
{
    public bool SupportsExtension(string extension)
        => extension.Equals(".csv", StringComparison.OrdinalIgnoreCase);

    public async Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        if (!SupportsExtension(extension))
        {
            throw new PaperReadException("Only .csv is read by this reader.");
        }

        using var timeout = PaperReaderGuard.LinkedTimeout(cancellationToken);
        var bytes = await PaperReaderGuard.ReadCappedAsync(content, timeout.Token);
        PaperReaderGuard.RequireNotBinary(bytes, "The file does not start like CSV text, so it was refused.");
        var records = ReadRecords(PaperReaderGuard.ReadText(bytes));
        var table = BuildTable(records);
        return new PaperDocument(PaperFormat.Csv, Array.Empty<PaperLine>(), new[] { table }, Array.Empty<string>())
        {
            PageCount = 1,
        };
    }

    internal static List<List<string>> ReadRecords(string text)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (c == ',')
            {
                record.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\n')
            {
                record.Add(field.ToString());
                field.Clear();
                records.Add(record);
                record = new List<string>();
            }
            else if (c != '\r')
            {
                field.Append(c);
            }
        }

        if (quoted)
        {
            throw new PaperReadException($"Row {records.Count + 1}: the value could not be read.");
        }

        if (field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            records.Add(record);
        }

        return records;
    }

    private static PaperTable BuildTable(List<List<string>> records)
    {
        var rows = new List<IReadOnlyList<PaperCell>>();
        List<string> headers = new();
        for (var i = 0; i < records.Count; i++)
        {
            var record = records[i];
            if (record.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var cells = record.Select((cell, column) => new PaperCell(cell, 1, i + 1, column)).ToList();
            if (i == 0 && LooksLikeHeader(record))
            {
                headers = cells.Select(cell => cell.Text.Trim()).ToList();
            }
            else
            {
                rows.Add(cells);
            }
        }

        return new PaperTable(headers, rows, 1);
    }

    /// <summary>A header row holds labels, not values: no cell may read as an amount or a date.</summary>
    private static bool LooksLikeHeader(List<string> record)
        => record.Count(cell => !string.IsNullOrWhiteSpace(cell)) >= 2
           && !record.Any(cell => PaperValues.IsAmount(cell) || PaperValues.IsDate(cell));
}
