using System.Net;
using System.Text;
using Application.Interfaces;
using Backend.Hosting;
using Backend.Security;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Infrastructure.Options;
using Infrastructure.Pii;
using Infrastructure.Pii.Detectors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TrueBalance.Desktop;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Desktop;

/// <summary>
/// Desktop mode stays on the encrypted SQLite file, serves screens from inside
/// the program, and masks its own log.
/// </summary>
// These tests set process-wide environment variables (the web root, the connection
// string) while a host builds, so they run one after another, never side by side.
[Collection("ProcessEnvironment")]
public sealed class DesktopStoreTests : IDisposable
{
    private const string Postgres =
        "Host=127.0.0.1;Port=1;Database=notbooks;Username=unused;Password=secret;Timeout=1";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "tb-desktop-" + Guid.NewGuid().ToString("N"));
    private readonly string? _previousConnection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");

    private static readonly IPiiMasker Masker = new PiiMasker(
        Options.Create(new PiiOptions { FingerprintKey = FakePii.TestKeyBase64 }),
        PiiDetectors.All());

    public DesktopStoreTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", _previousConnection);
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // The books file can still be closing. The folder is under the temp directory.
        }
    }

    [WindowsFact]
    public async Task A_postgres_connection_string_still_opens_the_encrypted_sqlite_store()
    {
        var data = Path.Combine(_root, "data");
        var screens = Path.Combine(_root, "screens");
        Directory.CreateDirectory(screens);
        File.WriteAllText(
            Path.Combine(screens, "index.html"),
            "<html><head><title>TrueBalance</title></head><body>embedded-screens</body></html>");
        File.WriteAllText(Path.Combine(_root, ".env"), "ConnectionStrings__DefaultConnection=" + Postgres);
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", Postgres);

        var notes = new List<string>();
        WebApplication? app = null;
        try
        {
            using (var scope = DesktopLaunch.Open(
                new[] { "--ConnectionStrings:DefaultConnection=" + Postgres },
                screens,
                notes,
                _root))
            {
                app = BackendHost.Build(scope.Args, HostMode.Desktop, data);
            }

            await app.StartAsync();

            using (var serviceScope = app.Services.CreateScope())
            {
                var db = serviceScope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
                Assert.IsType<SqliteOfflineCPADbContext>(db);
            }

            var location = app.Services.GetRequiredService<BooksDatabaseLocation>();
            var webRoot = app.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath;
            Assert.StartsWith(Path.GetFullPath(data), Path.GetFullPath(location.DatabasePath));
            Assert.EndsWith("truebalance.db", location.DatabasePath);
            Assert.Equal(Path.GetFullPath(screens), Path.GetFullPath(webRoot));

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var page = await client.GetAsync($"http://127.0.0.1:{ListeningPort(app)}/");
            var html = await page.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains("embedded-screens", html);

            Assert.Single(notes);
            Assert.Equal(DesktopLaunch.IgnoredSettingLine, notes[0]);
            Assert.DoesNotContain("secret", notes[0]);
            Assert.DoesNotContain("notbooks", notes[0]);
        }
        finally
        {
            if (app is not null)
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }
    }

    [Fact]
    public void Missing_screen_resources_fail()
    {
        var destination = Path.Combine(_root, "missing");
        var error = Assert.Throws<InvalidOperationException>(() =>
            EmbeddedScreens.Materialize(typeof(DesktopLaunch).Assembly, destination));

        Assert.Equal("The app's screens are not inside the program.", error.Message);
        Assert.False(File.Exists(Path.Combine(destination, "index.html")));
    }

    [Fact]
    public void Materialize_writes_screens_under_the_destination_and_not_outside_it()
    {
        var destination = Path.Combine(_root, "out");
        EmbeddedScreens.Materialize(
            new (string Name, Func<Stream> Open)[]
            {
                ("screens/index.html", () => new MemoryStream(Encoding.UTF8.GetBytes("<html>inside</html>"))),
                ("screens/assets\\app.js", () => new MemoryStream(Encoding.UTF8.GetBytes("var x=1;"))),
                ("screens/../outside.txt", () => new MemoryStream(Encoding.UTF8.GetBytes("nope"))),
            },
            destination);

        Assert.Equal("<html>inside</html>", File.ReadAllText(Path.Combine(destination, "index.html")));
        Assert.Equal("var x=1;", File.ReadAllText(Path.Combine(destination, "assets", "app.js")));
        Assert.False(File.Exists(Path.Combine(_root, "outside.txt")));
    }

    [Fact]
    public void The_desktop_project_embeds_screens_instead_of_copying_them_beside_the_exe()
    {
        var project = File.ReadAllText(DesktopProject());
        Assert.Contains("EmbeddedResource Include=\"wwwroot\\**\\*\"", project);
        // Only the license texts may sit beside the exe (TD-091). Anything else copied there, screens included, fails.
        var copied = System.Xml.Linq.XDocument.Parse(project).Descendants()
            .Where(e => e.Attribute("CopyToPublishDirectory") is not null || e.Element("CopyToPublishDirectory") is not null)
            .Select(e => ((string?)e.Attribute("Include") ?? (string?)e.Attribute("Update") ?? "").Split('\\')[^1])
            .Order(StringComparer.Ordinal);
        Assert.Equal(new[] { "LICENSE", "NOTICE", "THIRD-PARTY-LICENSES.txt" }, copied);
    }

    [Fact]
    public void A_fake_ssn_in_an_exception_is_masked_and_the_log_rotates_at_the_cap()
    {
        var folder = Path.Combine(_root, "logs");
        var log = new DesktopLog();
        log.Start(folder, Masker.Mask, capBytes: 180);
        log.Error("failed", new InvalidOperationException("ssn " + FakePii.SsnFormatted));

        var current = Path.Combine(folder, "desktop.log");
        var masked = File.ReadAllText(current);
        Assert.DoesNotContain(FakePii.SsnFormatted, masked);
        Assert.Contains("SSN", masked);

        log.Info(new string('x', 400));

        var archived = Path.Combine(folder, "desktop.1.log");
        Assert.True(File.Exists(archived));
        Assert.Contains("SSN", File.ReadAllText(archived));
        Assert.DoesNotContain(FakePii.SsnFormatted, File.ReadAllText(archived));
        Assert.DoesNotContain(FakePii.SsnFormatted, File.ReadAllText(current));
        Assert.InRange(Directory.GetFiles(folder, "desktop*.log").Length, 2, DesktopLog.FilesToKeep + 1);
    }

    [Fact]
    public void A_crash_report_shows_the_plain_dialog_and_one_masked_log_line()
    {
        var folder = Path.Combine(_root, "crash-logs");
        var log = new DesktopLog();
        log.Start(folder, Masker.Mask, capBytes: 4096);
        string? dialog = null;

        CrashReport.Report(
            new InvalidOperationException("ssn " + FakePii.SsnFormatted),
            text => dialog = text,
            (message, exception) => log.Error(message, exception!));

        var written = File.ReadAllText(Path.Combine(folder, "desktop.log"));
        Assert.Equal(CrashReport.DialogText, dialog);
        Assert.Equal("TrueBalance hit a problem. Your books file was not changed by this message. Details are in the log in your TrueBalance folder.", dialog);
        Assert.DoesNotContain(FakePii.SsnFormatted, written);
        Assert.Contains("SSN", written);
    }

    [Fact]
    public void Desktop_source_has_no_HttpClient_except_the_self_test()
    {
        var desktop = Path.GetDirectoryName(DesktopProject())!;
        var hits = Directory.EnumerateFiles(desktop, "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("new HttpClient", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[] { "SelfTestRunner.cs" }, hits);

        var mainForm = File.ReadAllText(Path.Combine(desktop, "MainForm.cs"));
        foreach (var setting in new[]
        {
            "AreDevToolsEnabled",
            "AreDefaultContextMenusEnabled",
            "AreBrowserAcceleratorKeysEnabled",
            "AreHostObjectsAllowed",
            "IsZoomControlEnabled",
            "IsPinchZoomEnabled",
            "IsSwipeNavigationEnabled",
            "IsStatusBarEnabled",
            "IsPasswordAutosaveEnabled",
            "IsGeneralAutofillEnabled",
            "IsReputationCheckingRequired",
        })
        {
            Assert.Contains($"settings.{setting} = false;", mainForm, StringComparison.Ordinal);
        }

        var repo = new DirectoryInfo(desktop).Parent?.Parent?.Parent
            ?? throw new InvalidOperationException("The repo root was not found from the Desktop project.");
        var workflow = File.ReadAllText(Path.Combine(repo.FullName, ".github", "workflows", "ci.yml"));
        Assert.Contains("Get-FileHash", workflow, StringComparison.Ordinal);
        Assert.Contains("TrueBalance.exe SHA-256:", workflow, StringComparison.Ordinal);
    }

    /// <summary>
    /// BG-135: SmartScreen must be off before the first navigation, not after. Microsoft documents
    /// that SmartScreen is on by default in the WebView2 runtime and sends user information to
    /// Microsoft unless the app turns it off, so a late assignment would leave the first page load
    /// checked. The window applies its settings in the CoreWebView2InitializationCompleted handler,
    /// which fires during EnsureCoreWebView2Async, before the Navigate call that follows it. This
    /// source check fails if the assignment leaves that handler, or if the handler is subscribed
    /// after the ensure, or if a navigation ever precedes the ensure.
    /// </summary>
    [Fact]
    public void Reputation_checking_is_off_before_the_first_navigation()
    {
        var mainForm = File.ReadAllText(Path.Combine(Path.GetDirectoryName(DesktopProject())!, "MainForm.cs"));
        var subscribe = mainForm.IndexOf("CoreWebView2InitializationCompleted += ViewReady", StringComparison.Ordinal);
        var ensure = mainForm.IndexOf("EnsureCoreWebView2Async", StringComparison.Ordinal);
        var firstNavigate = mainForm.IndexOf(".Navigate(", StringComparison.Ordinal);
        var handler = mainForm.IndexOf("private void ViewReady", StringComparison.Ordinal);
        var setting = mainForm.IndexOf("settings.IsReputationCheckingRequired = false;", StringComparison.Ordinal);
        Assert.True(subscribe >= 0 && ensure >= 0 && firstNavigate >= 0 && handler >= 0 && setting >= 0,
            "MainForm.cs lost one of: the ViewReady subscription, the ensure, the first navigation, the handler, the setting");
        Assert.True(subscribe < ensure, "the settings handler is subscribed after EnsureCoreWebView2Async");
        Assert.True(ensure < firstNavigate, "a navigation happens before EnsureCoreWebView2Async returns");
        Assert.True(handler < setting, "IsReputationCheckingRequired is not set inside the ViewReady handler");
        var nextMethod = mainForm.IndexOf("private void NavigationStarting", StringComparison.Ordinal);
        Assert.True(nextMethod < 0 || setting < nextMethod,
            "IsReputationCheckingRequired is set outside the ViewReady handler");
    }

    /// <summary>
    /// BG-139 / BG-149: the CPA packet and report export buttons used to drop files silently
    /// because the window either lacked a DownloadStarting handler or ran SaveFileDialog
    /// without a deferral and never waited for StateChanged / File.Exists.
    /// </summary>
    [Fact]
    public void Downloads_ask_where_to_save()
    {
        var mainForm = File.ReadAllText(Path.Combine(Path.GetDirectoryName(DesktopProject())!, "MainForm.cs"));
        Assert.Contains("core.DownloadStarting += DownloadStarting;", mainForm, StringComparison.Ordinal);
        Assert.Contains("e.GetDeferral();", mainForm, StringComparison.Ordinal);
        Assert.Contains("deferral.Complete();", mainForm, StringComparison.Ordinal);
        Assert.Contains("new SaveFileDialog", mainForm, StringComparison.Ordinal);
        Assert.Contains("e.ResultFilePath = dialog.FileName;", mainForm, StringComparison.Ordinal);
        Assert.Contains("e.Handled = true;", mainForm, StringComparison.Ordinal);
        Assert.Contains("e.Cancel = true;", mainForm, StringComparison.Ordinal);
        Assert.Contains("operation.StateChanged += OnStateChanged;", mainForm, StringComparison.Ordinal);
        Assert.Contains("CoreWebView2DownloadState.Completed", mainForm, StringComparison.Ordinal);
        Assert.Contains("DownloadSaveOutcome.VerifySavedFileJson", mainForm, StringComparison.Ordinal);
        Assert.Contains("webView.PostWebMessageAsJson(json);", mainForm, StringComparison.Ordinal);
    }

    private static int ListeningPort(WebApplication app)
    {
        var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
        if (port > 0)
        {
            return port;
        }

        var address = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
        return address is null ? 0 : new Uri(address).Port;
    }

    private static string DesktopProject()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "OfflineCPA", "src", "Desktop", "Desktop.csproj");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Desktop.csproj was not found from the test output folder.");
    }
}
