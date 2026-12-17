using System.Globalization;
using System.Text;
using Application.Interfaces;
using Application.Reports;
using ClosedXML.Excel;

namespace Infrastructure.Reporting;

/// <summary>
/// Renders a <see cref="ReportData"/> to CSV or an XLSX workbook. CSV is the table
/// only. XLSX writes amount columns as numbers and leaves every other cell as text.
/// </summary>
public sealed class ReportFileExporter : IReportExporter
{
    public Task<byte[]> ExportCsvAsync(ReportData report, CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', report.Columns.Select(Csv)));
        foreach (var row in report.Rows)
        {
            sb.AppendLine(string.Join(',', row.Select(Csv)));
        }
        return Task.FromResult(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    public Task<byte[]> ExportXlsxAsync(ReportData report, CancellationToken cancellationToken = default)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add(report.Name);
        worksheet.Cell(1, 1).Value = report.Title;
        worksheet.Cell(2, 1).Value = report.PeriodLabel;
        const int headerRow = 4;
        for (var c = 0; c < report.Columns.Count; c++)
        {
            worksheet.Cell(headerRow, c + 1).Value = report.Columns[c];
        }
        var row = headerRow + 1;
        foreach (var cells in report.Rows)
        {
            for (var c = 0; c < cells.Count; c++)
            {
                var cell = worksheet.Cell(row, c + 1);
                var text = cells[c];
                var header = c < report.Columns.Count ? report.Columns[c] : string.Empty;
                if (IsAmountColumn(header) && TryAmount(text, out var amount))
                {
                    cell.Value = amount;
                    cell.Style.NumberFormat.Format = NumberFormat(text);
                }
                else if (header == "Date" && TryDate(text, out var date, out var dateFormat))
                {
                    // A real date, so a CPA can sort and filter. Ids and references stay text.
                    cell.Value = date;
                    cell.Style.NumberFormat.Format = dateFormat;
                }
                else
                {
                    cell.Value = text;
                }
            }
            row++;
        }
        worksheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return Task.FromResult(stream.ToArray());
    }

    private static string Csv(string value)
    {
        var cell = StartsLikeFormula(value) ? "'" + value : value;
        return cell.Contains(',') || cell.Contains('"') || cell.Contains('\n') || cell.Contains('\r')
            ? "\"" + cell.Replace("\"", "\"\"") + "\""
            : cell;
    }

    /// <summary>Money and mile columns. A code column is not one of these, so "0100" stays text.</summary>
    private static bool IsAmountColumn(string header) =>
        header.Contains("amount", StringComparison.OrdinalIgnoreCase)
        || header.Contains("debit", StringComparison.OrdinalIgnoreCase)
        || header.Contains("credit", StringComparison.OrdinalIgnoreCase)
        || header.Contains("opening", StringComparison.OrdinalIgnoreCase)
        || header.Contains("miles", StringComparison.OrdinalIgnoreCase)
        || header.Contains("paid", StringComparison.OrdinalIgnoreCase);

    /// <summary>A decimal point marks money. A digit-only account code does not.</summary>
    private static bool TryAmount(string text, out decimal amount)
    {
        if (text.Contains('.')
            && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
            return true;
        amount = 0m;
        return false;
    }

    private static bool TryDate(string text, out DateTime date, out string format)
    {
        format = "yyyy-mm-dd";
        if (DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        format = "yyyy-mm-dd hh:mm";
        return DateTime.TryParseExact(text, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static string NumberFormat(string text)
    {
        var dot = text.IndexOf('.');
        var places = dot < 0 ? 0 : text.Length - dot - 1;
        return places == 0 ? "0" : "0." + new string('0', places);
    }

    /// <summary>
    /// A cell starting with =, +, -, @, a tab or a carriage return is read as a
    /// formula when the CSV is opened in a spreadsheet (OWASP CSV injection), so a
    /// single-quote prefix forces text. Plain numbers such as -12.50 stay numeric.
    /// </summary>
    private static bool StartsLikeFormula(string value)
    {
        if (value.Length == 0 || value[0] is not ('=' or '+' or '-' or '@' or '\t' or '\r'))
        {
            return false;
        }
        return !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _);
    }
}
