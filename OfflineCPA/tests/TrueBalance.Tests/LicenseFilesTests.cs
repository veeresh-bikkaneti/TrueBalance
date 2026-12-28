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
        var words = notice.Split(new char[] { ' ', ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        Assert.Empty(nuget.Distinct().Where(n => !words.Contains(n)));

        foreach (var app in new[] { Path.Combine("OfflineCPA", "frontend"), Path.Combine("site", "roadmap") })
        {
            using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, app, "package.json")));
            Assert.Equal("Apache-2.0", package.RootElement.GetProperty("license").GetString());
            Assert.Empty(package.RootElement.GetProperty("dependencies").EnumerateObject().Select(d => d.Name)
                .Where(n => !words.Contains(n) && !notice.Contains(n.Replace("@fontsource/", "").Replace('-', ' '), StringComparison.OrdinalIgnoreCase)));
        }
    }

    /// <summary>TD-091: the full license texts travel with the download.</summary>
    [Fact]
    public void The_full_license_texts_cover_every_shipped_package_and_travel_with_the_download()
    {
        var root = RepoRoot();
        var texts = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-LICENSES.txt"));

        using var nuget = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "OfflineCPA", "src", "Desktop", "packages.lock.json")));
        var shipped = nuget.RootElement.GetProperty("dependencies").EnumerateObject().SelectMany(f => f.Value.EnumerateObject())
            .Where(p => p.Value.GetProperty("type").GetString() != "Project")
            .Select(p => $"{p.Name} {p.Value.GetProperty("resolved").GetString()} |").ToList();
        using var npm = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "OfflineCPA", "frontend", "package-lock.json")));
        shipped.AddRange(npm.RootElement.GetProperty("packages").EnumerateObject()
            .Where(p => p.Name.Length > 0 && !(p.Value.TryGetProperty("dev", out var dev) && dev.GetBoolean()))
            .Select(p => $"{p.Name[(p.Name.LastIndexOf("node_modules/") + 13)..]} {p.Value.GetProperty("version").GetString()}"));
        Assert.Empty(shipped.Where(entry => !texts.Contains(entry)));
        foreach (var expected in new[] { "Permission is hereby granted", "SIL OPEN FONT LICENSE", "TERMS AND CONDITIONS FOR USE",
            "Redistributions in binary form", "Microsoft.NETCore.App.Runtime.win-x64", "Carlito Project Authors" })
            Assert.Contains(expected, texts);

        var project = File.ReadAllText(Path.Combine(root, "OfflineCPA", "src", "Desktop", "Desktop.csproj"));
        var release = File.ReadAllText(Path.Combine(root, ".github", "workflows", "release.yml"));
        foreach (var file in new[] { "THIRD-PARTY-LICENSES.txt", "LICENSE", "NOTICE" })
        {
            Assert.Contains($@"..\..\..\{file}""", project);
            Assert.Contains($"release/{file}", release.Split("gh release create")[1]);
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Repo root not found above the test output.");
    }
}
