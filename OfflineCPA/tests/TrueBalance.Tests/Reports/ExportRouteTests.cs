using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-149 round 3, through the real HTTP host from fresh seeded books with zero postings:
/// the backend writes every export to disk itself and returns { savedTo, fileName }; the audit
/// entry is written only after the file exists and is non-empty. A failed write answers a
/// visible error and leaves no audit row.
/// </summary>
public sealed class ExportRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-export-route", Guid.NewGuid().ToString("N"));

    public ExportRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Export_csv_from_fresh_books_writes_file_on_disk_with_one_audit_entry()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var export = await host.GetAsync("/api/reports/trial-balance?year=2026&format=csv");

        var savedTo = export.GetProperty("savedTo").GetString();
        var fileName = export.GetProperty("fileName").GetString();
        Assert.False(string.IsNullOrWhiteSpace(savedTo), "Export response carried no savedTo path.");
        Assert.False(string.IsNullOrWhiteSpace(fileName), "Export response carried no fileName.");
        Assert.True(File.Exists(savedTo), $"Export file was not written to disk: {savedTo}");
        Assert.True(new FileInfo(savedTo).Length > 0, "Export file is zero bytes.");
        Assert.Equal(Path.GetFileName(savedTo), fileName);

        // Exactly one audit entry, written only after the file existed.
        var audit = await host.GetAsync("/api/ledger/audit");
        var exportRows = audit.EnumerateArray()
            .Where(r => r.GetProperty("action").GetString() == "ReportExported")
            .ToList();
        Assert.Single(exportRows);
    }

    [Fact]
    public async Task Export_with_failing_writer_returns_error_and_zero_audit_entries()
    {
        // Force the real IExportFileWriter to fail: TestHost points Exports:Directory at
        // <root>/data/exports, and BackendHost.Build offers no service-replacement seam, so a
        // plain file is placed where the exports directory must be created. Directory.CreateDirectory
        // throws, the route takes the same catch branch a throwing writer would, and the answer
        // must be a visible error with no audit entry.
        Directory.CreateDirectory(Path.Combine(_root, "data"));
        File.WriteAllText(Path.Combine(_root, "data", "exports"), "this file blocks the exports directory");

        await using var host = await TestHost.OpenAsync(_root);

        var response = await host.GetResponseAsync("/api/reports/trial-balance?year=2026&format=csv");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await TestHost.BodyAsync(response);
        Assert.False(string.IsNullOrWhiteSpace(body), "The failed export answered no error message at all.");
        Assert.Contains("could not be saved", body, StringComparison.OrdinalIgnoreCase);

        // No file was saved, so no ReportExported audit row may exist.
        var audit = await host.GetAsync("/api/ledger/audit");
        var exportRows = audit.EnumerateArray()
            .Where(r => r.GetProperty("action").GetString() == "ReportExported")
            .ToList();
        Assert.Empty(exportRows);
    }

    [Fact]
    public async Task Cpa_packet_export_writes_file_on_disk_with_one_audit_entry()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var export = await host.PostAsync("/api/exports/cpa-packet", new { taxYear = 2026 });

        var savedTo = export.GetProperty("savedTo").GetString();
        var fileName = export.GetProperty("fileName").GetString();
        Assert.False(string.IsNullOrWhiteSpace(savedTo), "CPA packet response carried no savedTo path.");
        Assert.False(string.IsNullOrWhiteSpace(fileName), "CPA packet response carried no fileName.");
        Assert.True(File.Exists(savedTo), $"CPA packet was not written to disk: {savedTo}");
        Assert.True(new FileInfo(savedTo).Length > 0, "CPA packet file is zero bytes.");
        Assert.Equal("TrueBalance_CPA_Packet_2026.zip", fileName);

        var audit = await host.GetAsync("/api/ledger/audit");
        var exportRows = audit.EnumerateArray()
            .Where(r => r.GetProperty("action").GetString() == "ReportExported")
            .ToList();
        Assert.Single(exportRows);
    }
}
