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
    /// BG-213: the header is found, not assumed. The shared detector looks down the first 20 records,
    /// so a preamble above the header no longer leaves the paper with no columns. Rows above the
    /// header are kept as lines (never as statement rows) and the person is told they were skipped.
    /// BG-214: when no record reads as a header, the columns are named Column 1..N so a person can
    /// still map by the sample value.
    /// </summary>
    private static (PaperTable Table, List<PaperLine> Lines, List<string> Warnings) BuildTable(List<List<string>> records)
    {
        var filled = new List<(int Index, List<string> Cells)>();
        for (var i = 0; i < records.Count; i++)
        {
            if (records[i].All(string.IsNullOrWhiteSpace)) continue;
            filled.Add((i, records[i]));
        }

        var detection = HeaderDetector.Detect(
            filled.Select(r => new HeaderCandidate(r.Cells, r.Index)).ToList(),
            cell => PaperValues.IsAmount(cell) || PaperValues.IsDate(cell),
            HeaderDetectionLimits.Csv);

        var firstBody = detection.Found ? detection.SourceRow + 1 : 0;
        var lines = new List<PaperLine>();
        var warnings = new List<string>();
        var rows = new List<IReadOnlyList<PaperCell>>();
        foreach (var (index, cells) in filled)
        {
            if (index < firstBody)
            {
                // BG-239: the header is not a skipped line; counting it warned on every ordinary CSV.
                if (index == detection.SourceRow) continue;

                var text = string.Join(' ', cells.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()));
                lines.Add(new PaperLine(text, 1, index + 1));
                continue;
            }

            rows.Add(cells.Select((cell, column) => new PaperCell(cell, 1, index + 1, column)).ToList());
        }

        if (lines.Count > 0)
        {
            warnings.Add(lines.Count == 1
                ? "1 line above the header was skipped."
                : $"{lines.Count} lines above the header were skipped.");
        }

        if (!detection.Found && filled.Count > 0)
        {
            warnings.Add("No header line was found, so the columns are numbered.");
        }

        var width = filled.Count == 0 ? 0 : filled.Max(r => r.Cells.Count);
        var headers = detection.Found ? detection.Labels : HeaderDetector.ColumnLabels(width);
        var table = new PaperTable(headers, rows, 1) { HeadersDetected = detection.Found };
        return (table, lines, warnings);
    }
}
