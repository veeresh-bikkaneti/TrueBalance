using System.Text;

using Application.Papers.Headers;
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
        var (table, lines, warnings) = BuildTable(records);
        return new PaperDocument(PaperFormat.Csv, lines, new[] { table }, warnings)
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

    /// <summary>
    /// BG-213, BG-214: the shared header rule finds the header, or numbers the columns. A CSV's only
    /// document lines are the ones it skipped above the header.
    /// </summary>
    private static (PaperTable Table, List<PaperLine> Lines, List<string> Warnings) BuildTable(List<List<string>> records)
    {
        var rows = new List<IReadOnlyList<PaperCell>>();
        for (var i = 0; i < records.Count; i++)
        {
            if (records[i].All(string.IsNullOrWhiteSpace)) continue;
            rows.Add(records[i].Select((cell, column) => new PaperCell(cell, 1, i + 1, column)).ToList());
        }

        // A CSV with a header and nothing under it is an empty export, not one odd line of data.
        var table = HeaderRows.ToTable(rows, 1, PaperValues.Checks, headerMayStandAlone: true);
        var lines = table.SkippedAbove.Select(row => new PaperLine(row[0].Text, 1, row[0].Row)).ToList();
        var warnings = HeaderRows.Warnings(new[] { table }).ToList();
        if (!table.HeadersDetected && rows.Count > 0)
        {
            warnings.Add("No header line was found, so the columns are numbered.");
        }

        return (table, lines, warnings);
    }
}
