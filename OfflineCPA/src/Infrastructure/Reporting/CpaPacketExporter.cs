using System.IO.Compression;
using System.Text;
using Application.Interfaces;
using Application.Ledger;
using Application.Reports;

namespace Infrastructure.Reporting;

/// <summary>
/// Builds one zip per tax year: every report as CSV and XLSX, plus a README that
/// lists the files, the masking mode and the pre-export warnings. Recordkeeping
/// support for a CPA, not tax or legal advice.
/// </summary>
public sealed class CpaPacketExporter(BuildReport buildReport, IReportExporter files, ILedgerStore ledger) : ICpaPacketExporter
{
    private static readonly ReportKind[] PacketReports =
    [
        ReportKind.TrialBalance,
        ReportKind.ProfitAndLoss,
        ReportKind.BalanceSheet,
        ReportKind.GeneralLedger,
        ReportKind.TaxLineSummary,
        ReportKind.ReceiptsIndex,
        ReportKind.MileageLog,
        ReportKind.ExpenseList,
        ReportKind.Vendor1099Summary,
        ReportKind.EventLog,
        ReportKind.CashFlow,
        ReportKind.Reconciliation
    ];

    public async Task<byte[]> BuildPacketAsync(int taxYear, CancellationToken cancellationToken = default)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var readme = new StringBuilder();
            readme.AppendLine($"TrueBalance CPA packet, tax year {taxYear}");
            readme.AppendLine($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC");
            readme.AppendLine("PII masking: every memo and account name is masked; no raw PII is included.");
            readme.AppendLine("Recordkeeping support only. This is not a tax return and not tax advice or legal advice.");
            readme.AppendLine();
            readme.AppendLine("Periods:");
            var periods = await ledger.PeriodViewsAsync(cancellationToken);
            foreach (var period in periods.Where(p => p.StartDate.Year <= taxYear && p.EndDate.Year >= taxYear).OrderBy(p => p.StartDate))
                readme.AppendLine($"- {period.Name}: {(period.IsLocked ? "locked" : "open")}");
            if (!periods.Any(p => p.StartDate.Year <= taxYear && p.EndDate.Year >= taxYear))
                readme.AppendLine("- No periods are recorded for this year.");
            readme.AppendLine();
            readme.AppendLine("Files:");

            var warnings = new List<string>();
            string? basis = null;
            foreach (var kind in PacketReports)
            {
                var result = await buildReport.HandleAsync(new ReportQuery(kind, taxYear), cancellationToken);
                var name = result.Report.Name;
                await WriteEntryAsync(archive, $"{name}.csv", await files.ExportCsvAsync(result.Report, cancellationToken), cancellationToken);
                await WriteEntryAsync(archive, $"{name}.xlsx", await files.ExportXlsxAsync(result.Report, cancellationToken), cancellationToken);
                readme.AppendLine($"- {name}.csv and {name}.xlsx: {result.Report.Title}");
                warnings.AddRange(result.Warnings);
                basis ??= result.Basis;
            }

            readme.AppendLine();
            readme.AppendLine($"Recordkeeping basis: {basis ?? "cash"}. Each .xlsx carries the title, the date range and the basis label; each .csv is the table only. The label does not change any number.");

            if (warnings.Count > 0)
            {
                readme.AppendLine();
                readme.AppendLine("Warnings:");
                foreach (var warning in warnings.Distinct())
                {
                    readme.AppendLine($"- {warning}");
                }
            }

            await WriteEntryAsync(archive, "README.txt", Encoding.UTF8.GetBytes(readme.ToString()), cancellationToken);
        }
        return output.ToArray();
    }

    private static async Task WriteEntryAsync(ZipArchive archive, string name, byte[] content, CancellationToken ct)
    {
        var entry = archive.CreateEntry(name);
        await using var stream = entry.Open();
        await stream.WriteAsync(content, ct);
    }
}
