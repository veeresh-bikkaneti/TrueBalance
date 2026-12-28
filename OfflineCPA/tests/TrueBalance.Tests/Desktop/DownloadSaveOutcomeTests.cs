using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Backend.Hosting;
using Backend.Security;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Desktop;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Desktop;

public sealed class DownloadSaveOutcomeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tb-download-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void VerifySavedFileJson_returns_ok_with_real_folder_and_filename_when_file_exists()
    {
        var exportDir = Path.Combine(_root, "exports");
        Directory.CreateDirectory(exportDir);
        var filePath = Path.Combine(exportDir, "profit-and-loss.csv");
        File.WriteAllText(filePath, "Account,Amount\nGroceries,70.44\n", Encoding.UTF8);

        var json = DownloadSaveOutcome.VerifySavedFileJson(filePath, downloadCompleted: true);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("tb-download-result", root.GetProperty("type").GetString());
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal(Path.GetFullPath(filePath), root.GetProperty("path").GetString());
        Assert.Equal(Path.GetFullPath(exportDir), root.GetProperty("folder").GetString());
        Assert.Equal("profit-and-loss.csv", root.GetProperty("fileName").GetString());
        Assert.True(File.Exists(root.GetProperty("path").GetString()));
    }

    [Fact]
    public void VerifySavedFileJson_returns_failure_when_file_does_not_exist_on_disk()
    {
        var missingPath = Path.Combine(_root, "missing", "profit-and-loss.csv");

        var json = DownloadSaveOutcome.VerifySavedFileJson(missingPath, downloadCompleted: true);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("tb-download-result", root.GetProperty("type").GetString());
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.False(root.GetProperty("cancelled").GetBoolean());
        Assert.Equal(DownloadSaveOutcome.SaveFailedMessage, root.GetProperty("error").GetString());
    }

    [Fact]
    public void VerifySavedFileJson_returns_failure_when_download_was_interrupted_even_if_file_exists()
    {
        var filePath = Path.Combine(_root, "partial.xlsx");
        File.WriteAllBytes(filePath, new byte[] { 0x50, 0x4B });

        var json = DownloadSaveOutcome.VerifySavedFileJson(filePath, downloadCompleted: false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("tb-download-result", root.GetProperty("type").GetString());
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.False(root.GetProperty("cancelled").GetBoolean());
        Assert.Equal(DownloadSaveOutcome.SaveFailedMessage, root.GetProperty("error").GetString());
    }

    [Fact]
    public void CancelledJson_reports_cancelled_without_error()
    {
        var json = DownloadSaveOutcome.CancelledJson();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("tb-download-result", root.GetProperty("type").GetString());
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.True(root.GetProperty("cancelled").GetBoolean());
        Assert.False(root.TryGetProperty("error", out _));
    }

    [Theory]
    [InlineData(null, "TrueBalance export")]
    [InlineData("", "TrueBalance export")]
    [InlineData("   ", "TrueBalance export")]
    [InlineData("profit-and-loss.csv", "profit-and-loss.csv")]
    [InlineData(@"C:\Users\placeholder\Downloads\TrueBalance_CPA_Packet_2026.zip", "TrueBalance_CPA_Packet_2026.zip")]
    public void ResolveInitialFileName_uses_suggested_name_or_default(string? input, string expected)
    {
        Assert.Equal(expected, DownloadSaveOutcome.ResolveInitialFileName(input));
    }
}

[Collection("ProcessEnvironment")]
public sealed class DesktopExportDiskTests : SqliteStoreTestBase
{
    [WindowsFact]
    public async Task Desktop_host_exports_csv_xlsx_and_cpa_packet_to_disk()
    {
        var screens = Path.Combine(Root, "screens");
        Directory.CreateDirectory(screens);
        File.WriteAllText(
            Path.Combine(screens, "index.html"),
            "<html><head><meta name=\"tb-token\" content=\"placeholder\"></head><body><div id=\"root\"></div></body></html>");

        var notes = new List<string>();
        WebApplication app;
        using (var scope = DesktopLaunch.Open(
            new[] { "--Exports:Directory=" + Path.Combine(Root, "data", "exports") }, screens, notes, Root))
        {
            app = BackendHost.Build(scope.Args, HostMode.Desktop, Path.Combine(Root, "data"));
        }

        await app.StartAsync();
        try
        {
            var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
            var token = app.Services.GetRequiredService<LaunchToken>().Value;
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };

            await SelfTestChecks.RunFlowAsync(http, token, async () =>
            {
                using var serviceScope = app.Services.CreateScope();
                var db = serviceScope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
                db.Periods.Add(Period.Create("Fake year", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
                await db.SaveChangesAsync();
            }, _ => { }, Path.Combine(Root, "data"));

            var exportDir = Path.Combine(Root, "saved-exports");
            Directory.CreateDirectory(exportDir);

            await AssertExportWrittenToDiskAsync(
                http, token, HttpMethod.Get, "/api/reports/profit-and-loss?year=2026&format=csv",
                null, exportDir, "profit-and-loss-2026.csv",
                bytes => Assert.Contains("Groceries", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal));

            await AssertExportWrittenToDiskAsync(
                http, token, HttpMethod.Get, "/api/reports/profit-and-loss?year=2026&format=xlsx",
                null, exportDir, "profit-and-loss-2026.xlsx",
                bytes => Assert.Equal(new byte[] { 0x50, 0x4B }, bytes[..2]));

            await AssertExportWrittenToDiskAsync(
                http, token, HttpMethod.Post, "/api/exports/cpa-packet",
                JsonContent.Create(new { taxYear = 2026 }), exportDir, "TrueBalance_CPA_Packet_2026.zip",
                bytes => Assert.Equal(new byte[] { 0x50, 0x4B }, bytes[..2]));
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static async Task AssertExportWrittenToDiskAsync(
        HttpClient http,
        string token,
        HttpMethod method,
        string path,
        HttpContent? body,
        string exportDir,
        string fileName,
        Action<byte[]> assertBytes)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body };
        request.Headers.Add(LocalRequestGuardMiddleware.TokenHeader, token);
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // BG-149: the backend writes the file itself and returns { savedTo, fileName }.
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var savedTo = doc.RootElement.GetProperty("savedTo").GetString();
        Assert.False(string.IsNullOrWhiteSpace(savedTo), "Export response carried no savedTo path.");
        Assert.True(File.Exists(savedTo), $"Export file not on disk: {savedTo}");

        var bytes = await File.ReadAllBytesAsync(savedTo);
        Assert.NotEmpty(bytes);
        assertBytes(bytes);

        var returnedName = doc.RootElement.GetProperty("fileName").GetString();
        // Collision suffixes (-1, -2) are expected when the same name is exported twice.
        Assert.StartsWith(Path.GetFileNameWithoutExtension(fileName), returnedName ?? string.Empty);
    }
}
