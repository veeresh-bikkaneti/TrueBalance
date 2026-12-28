using Backend.Hosting;
using Backend.Security;
using Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Desktop;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Desktop;

/// <summary>TD-160: --self-test keeps its files in its temp folder and removes them.</summary>
[Collection("ProcessEnvironment")]
public sealed class SelfTestFolderTests : SqliteStoreTestBase
{
    [Fact]
    public async Task The_self_test_host_writes_exports_under_its_temp_folder()
    {
        var folder = Path.Combine(Root, "selftest");
        // Server mode, because Desktop mode needs Windows DPAPI; both bind the same Exports section.
        string[] args =
        [
            "--contentRoot", Root,
            "--Uploads:Directory", Path.Combine(folder, "user-assets"),
            "--Bookkeeping:InputDirectory", Path.Combine(folder, "input"),
            "--ConnectionStrings:DefaultConnection=",
            .. AppFolders.SelfTestArgs(folder),
        ];

        using var app = BackendHost.Build(args, HostMode.Server, dataFolder: null);
        await app.StartAsync();
        try
        {
            var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            await SelfTestChecks.RunFlowAsync(http, app.Services.GetRequiredService<LaunchToken>().Value, async () =>
            {
                using var serviceScope = app.Services.CreateScope();
                var db = serviceScope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
                db.Periods.Add(Domain.Entities.Period.Create("Fake year", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
                await db.SaveChangesAsync();
            }, _ => { });
        }
        finally
        {
            await app.StopAsync();
        }

        var exports = Path.Combine(folder, "exports");
        Assert.True(Directory.Exists(exports), "The export was written outside the self-test folder.");
        Assert.NotEmpty(Directory.GetFiles(exports));
    }

    [Fact]
    public void Cleanup_releases_pooled_database_files_and_removes_the_folder()
    {
        var folder = Path.Combine(Root, "pooled");
        Directory.CreateDirectory(folder);
        using (var connection = new SqliteConnection("Data Source=" + Path.Combine(folder, "fake.db")))
        {
            connection.Open();
        }

        var warnings = new StringWriter();
        SelfTestCleanup.DeleteFolder(folder, warnings);

        Assert.False(Directory.Exists(folder));
        Assert.Empty(warnings.ToString());
        // Windows cannot delete an open file; Linux can, so look for the handle itself there.
        if (OperatingSystem.IsLinux())
        {
            Assert.DoesNotContain(
                Directory.GetFiles("/proc/self/fd"),
                fd => new FileInfo(fd).LinkTarget?.StartsWith(folder, StringComparison.Ordinal) == true);
        }
    }

    [Fact]
    public void Cleanup_warns_once_without_a_full_path_when_the_folder_stays()
    {
        var folder = Path.Combine(Root, "TrueBalance-selftest-fake");
        Directory.CreateDirectory(folder);
        var warnings = new StringWriter();

        SelfTestCleanup.DeleteFolder(folder, warnings, _ => throw new IOException("held"));

        var line = Assert.Single(warnings.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("TrueBalance-selftest-fake", line);
        Assert.DoesNotContain(Root, line);
    }

    [Fact]
    public void The_self_test_runner_starts_its_server_with_the_self_test_arguments()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) dir = dir.Parent;
        var runner = File.ReadAllText(Path.Combine(dir!.FullName, "OfflineCPA", "src", "Desktop", "SelfTestRunner.cs"));
        Assert.Contains("AppHost.StartAsync(AppFolders.SelfTestArgs(tempFolder), tempFolder)", runner);
    }
}
