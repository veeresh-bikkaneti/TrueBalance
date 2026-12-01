namespace Application.Interfaces;

/// <summary>
/// Port for the CPA packet: one zip per tax year holding every report as CSV and
/// XLSX plus a README that lists the files and the pre-export warnings.
/// </summary>
public interface ICpaPacketExporter
{
    Task<byte[]> BuildPacketAsync(int taxYear, bool includeFullTin, CancellationToken cancellationToken = default);
}
