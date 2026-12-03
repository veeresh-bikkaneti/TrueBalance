using System.Globalization;
using System.Text;
using Application.Interfaces;
using Application.Reports;
using ClosedXML.Excel;

namespace Infrastructure.Reporting;

/// <summary>
/// Renders a <see cref="ReportData"/> to CSV or an XLSX workbook. All values arrive
/// as pre-formatted text, so the adapter only writes cells; it never computes.
/// </summary>
public sealed class ReportFileExporter : IReportExporter
{
    public Task<byte[]> ExportCsvAsync(ReportData report, CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Csv(report.Title));
        sb.AppendLine(Csv(report.PeriodLabel));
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
                worksheet.Cell(row, c + 1).Value = cells[c];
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
