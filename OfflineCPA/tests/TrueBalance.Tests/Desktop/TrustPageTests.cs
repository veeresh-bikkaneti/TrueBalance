namespace TrueBalance.Tests.Desktop;

/// <summary>The trust page must say what the exe really leaves on the PC.</summary>
public class TrustPageTests
{
    [Fact]
    public void The_trust_page_names_the_temp_folder_the_single_file_app_unpacks_into()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "docs", "trust.md")))
            dir = dir.Parent;
        var repo = dir!.FullName;
        var project = File.ReadAllText(Path.Combine(repo, "OfflineCPA", "src", "Desktop", "Desktop.csproj"));
        var trust = File.ReadAllText(Path.Combine(repo, "docs", "trust.md"));

        // While the exe unpacks native files at first run, the page must say where they go.
        Assert.Contains("<IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>", project);
        Assert.Contains(@"%TEMP%\.net\TrueBalance", trust);
        Assert.DoesNotContain("Nothing is left anywhere else", trust);
    }
}
