using System.Text.Json;

namespace TrueBalance.Tests;

/// <summary>TD-077: the license is in the repo, and NOTICE names every package and font we ship.</summary>
public class LicenseFilesTests
{
    [Fact]
    public void The_license_is_there_and_notice_names_everything_that_ships()
    {
        var root = RepoRoot();
        Assert.Contains("Apache License", File.ReadAllText(Path.Combine(root, "LICENSE")));
        var notice = File.ReadAllText(Path.Combine(root, "NOTICE"));

        using var packages = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "OfflineCPA", "src", "Desktop", "packages.lock.json")));
        var nuget = packages.RootElement.GetProperty("dependencies").EnumerateObject().SelectMany(f => f.Value.EnumerateObject())
            .Where(p => p.Value.GetProperty("type").GetString() != "Project").Select(p => p.Name)
            .Where(n => n == "Microsoft.Web.WebView2" || !(n.StartsWith("Microsoft.") || n.StartsWith("System.")));
        var words = notice.Split([' ', ',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        Assert.Empty(nuget.Distinct().Where(n => !words.Contains(n)));

        foreach (var app in new[] { Path.Combine("OfflineCPA", "frontend"), Path.Combine("site", "roadmap") })
        {
            using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, app, "package.json")));
            Assert.Equal("Apache-2.0", package.RootElement.GetProperty("license").GetString());
            Assert.Empty(package.RootElement.GetProperty("dependencies").EnumerateObject().Select(d => d.Name)
                .Where(n => !words.Contains(n) && !notice.Contains(n.Replace("@fontsource/", "").Replace('-', ' '), StringComparison.OrdinalIgnoreCase)));
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Repo root not found above the test output.");
    }
}
