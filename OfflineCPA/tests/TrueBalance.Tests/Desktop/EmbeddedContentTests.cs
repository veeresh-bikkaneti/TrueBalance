using System.Text;
using TrueBalance.Desktop;

namespace TrueBalance.Tests.Desktop;

/// <summary>
/// The exe is one file: the seed charts and tax maps are inside it and unpack under
/// the data folder, never beside the exe.
/// </summary>
public sealed class EmbeddedContentTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tb-content-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static (string Name, Func<Stream> Open) Resource(string name, string text)
        => (name, () => new MemoryStream(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void Content_resources_unpack_under_the_destination_and_not_outside_it()
    {
        var destination = Path.Combine(_root, "content");
        var unpacked = EmbeddedScreens.MaterializeContentFrom(
            new[]
            {
                Resource("content/Seed/household.json", "{\"kind\":\"household\"}"),
                Resource("content/tax-maps/years\\2026.json", "{}"),
                Resource("content/../escape.json", "{}"),
                Resource("screens/index.html", "<html></html>"),
            },
            destination);

        Assert.Equal(Path.GetFullPath(destination), unpacked);
        Assert.Equal("{\"kind\":\"household\"}", File.ReadAllText(Path.Combine(destination, "Seed", "household.json")));
        Assert.True(File.Exists(Path.Combine(destination, "tax-maps", "years", "2026.json")));
        Assert.False(File.Exists(Path.Combine(_root, "escape.json")));
        Assert.False(File.Exists(Path.Combine(destination, "index.html")));
    }

    [Fact]
    public void Missing_content_resources_fail_with_a_plain_sentence()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            EmbeddedScreens.MaterializeContentFrom(new[] { Resource("screens/index.html", "x") }, Path.Combine(_root, "none")));

        Assert.Equal("The app's chart and tax files are not inside the program.", error.Message);
    }

    [Fact]
    public void The_desktop_project_embeds_the_seed_charts_and_tax_maps()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src", "Desktop", "Desktop.csproj")))
            dir = dir.Parent;
        var project = File.ReadAllText(Path.Combine(dir!.FullName, "OfflineCPA", "src", "Desktop", "Desktop.csproj"));

        Assert.Contains("LogicalName=\"content/Seed/", project);
        Assert.Contains("LogicalName=\"content/tax-maps/", project);
    }
}
