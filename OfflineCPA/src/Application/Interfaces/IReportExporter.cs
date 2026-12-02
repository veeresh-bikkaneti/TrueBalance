using Application.Reports;

namespace Application.Interfaces;

/// <summary>
/// Port for rendering a <see cref="ReportData"/> to a downloadable file. An adapter
/// renders data the app already computed; it never reads raw uploaded files, never
/// does math, and never opens a network connection.
/// </summary>
public interface IReportExporter
{
    Task<byte[]> ExportCsvAsync(ReportData report, CancellationToken cancellationToken = default);

    Task<byte[]> ExportXlsxAsync(ReportData report, CancellationToken cancellationToken = default);
}
