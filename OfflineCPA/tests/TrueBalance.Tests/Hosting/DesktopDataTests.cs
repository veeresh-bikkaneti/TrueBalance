using Backend.Hosting;

namespace TrueBalance.Tests.Hosting;

public sealed class DesktopDataTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"tb-data-{Guid.NewGuid():N}");

    public DesktopDataTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void The_default_folder_is_under_local_appdata()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DesktopData.AppFolderName);
        Assert.Equal(expected, DesktopData.DefaultFolder);
    }

    [Fact]
    public void EnsureFolder_creates_the_folder_and_is_idempotent()
    {
        var folder = Path.Combine(_root, "data");

        DesktopData.EnsureFolder(folder);
        Assert.True(Directory.Exists(folder));

        DesktopData.EnsureFolder(folder);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void Every_desktop_path_lives_under_the_data_folder()
    {
        var folder = DesktopData.EnsureFolder(Path.Combine(_root, "data"));
        Assert.StartsWith(folder, DesktopData.DatabaseFile(folder));
        Assert.StartsWith(folder, DesktopData.LogsFolder(folder));
        Assert.StartsWith(folder, DesktopData.FingerprintKeyFile(folder));
        Assert.StartsWith(folder, DesktopData.UploadsFolder(folder));
    }

    [Fact]
    public void Argument_beats_variable()
    {
        var arg = Path.Combine(_root, "from-arg");
        var env = Path.Combine(_root, "from-env");
        var chosen = DesktopData.ResolveOverride(new[] { DesktopData.FolderArgument, arg }, env);
        Assert.Equal(Path.GetFullPath(arg), chosen);
        Assert.True(Directory.Exists(arg));
        Assert.False(Directory.Exists(env));
    }

    [Fact]
    public void Variable_is_used_when_no_argument_is_given()
    {
        var env = Path.Combine(_root, "from-env");
        Assert.Equal(Path.GetFullPath(env), DesktopData.ResolveOverride(Array.Empty<string>(), env));
    }

    [Fact]
    public void Equals_form_of_the_argument_is_read()
    {
        var arg = Path.Combine(_root, "equals-form");
        Assert.Equal(Path.GetFullPath(arg), DesktopData.ResolveOverride(new[] { DesktopData.FolderArgument + "=" + arg }, null));
    }

    [Fact]
    public void Default_is_unchanged_when_neither_is_set_and_empty_values_count_as_unset()
    {
        Assert.Null(DesktopData.ResolveOverride(Array.Empty<string>(), null));
        Assert.Null(DesktopData.ResolveOverride(new[] { DesktopData.FolderArgument + "=" }, ""));
        Assert.Null(DesktopData.ResolveOverride(new[] { DesktopData.FolderArgument, "  " }, "   "));
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DesktopData.AppFolderName),
            DesktopData.DefaultFolder);
    }

    [Fact]
    public void Empty_argument_falls_through_to_the_variable()
    {
        var env = Path.Combine(_root, "from-env");
        Assert.Equal(Path.GetFullPath(env), DesktopData.ResolveOverride(new[] { DesktopData.FolderArgument + "=" }, env));
    }

    [Fact]
    public void A_relative_path_is_refused_with_a_plain_sentence()
    {
        var ex = Assert.Throws<DataFolderException>(() =>
            DesktopData.ResolveOverride(new[] { DesktopData.FolderArgument, "qa-data" }, null));
        Assert.Equal("The data folder must be a full path, such as C:\\TrueBalance-QA.", ex.Message);
    }

    [Fact]
    public void An_unwritable_folder_fails_loudly_and_does_not_fall_back()
    {
        var blocker = Path.Combine(_root, "a-file");
        File.WriteAllText(blocker, "not a folder");
        var ex = Assert.Throws<DataFolderException>(() =>
            DesktopData.ResolveOverride(new[] { DesktopData.FolderArgument, Path.Combine(blocker, "data") }, null));
        Assert.Contains("cannot write to the data folder", ex.Message);
    }

    [Fact]
    public void Every_folder_moves_with_the_chosen_folder()
    {
        var folder = Path.Combine(_root, "moved");
        Assert.StartsWith(folder, DesktopData.DatabaseFile(folder));
        Assert.StartsWith(folder, DesktopData.LogsFolder(folder));
        Assert.StartsWith(folder, DesktopData.FingerprintKeyFile(folder));
        Assert.StartsWith(folder, DesktopData.UploadsFolder(folder));
        Assert.StartsWith(folder, DesktopData.ScreensPath(folder));
        Assert.StartsWith(folder, DesktopData.ContentPath(folder));
        Assert.Equal(folder, Path.GetDirectoryName(TrueBalance.Desktop.AppFolders.WebView2Folder(folder)));
    }

    [Fact]
    public void Shipped_seed_tax_maps_and_screens_are_copied_under_the_folder()
    {
        var shipped = Path.Combine(_root, "shipped");
        Directory.CreateDirectory(Path.Combine(shipped, "Seed"));
        Directory.CreateDirectory(Path.Combine(shipped, "tax-maps", "2026"));
        Directory.CreateDirectory(Path.Combine(shipped, "wwwroot", "assets"));
        File.WriteAllText(Path.Combine(shipped, "Seed", "household.json"), "{}");
        File.WriteAllText(Path.Combine(shipped, "tax-maps", "2026", "map.json"), "{}");
        File.WriteAllText(Path.Combine(shipped, "wwwroot", "index.html"), "<html/>");
        File.WriteAllText(Path.Combine(shipped, "wwwroot", "assets", "app.js"), "1");
        var folder = Path.Combine(_root, "qa");

        DesktopData.CopyShippedFiles(shipped, folder);

        Assert.True(File.Exists(Path.Combine(DesktopData.ContentPath(folder), "Seed", "household.json")));
        Assert.True(File.Exists(Path.Combine(DesktopData.ContentPath(folder), "tax-maps", "2026", "map.json")));
        Assert.True(File.Exists(Path.Combine(DesktopData.ScreensPath(folder), "index.html")));
        Assert.True(File.Exists(Path.Combine(DesktopData.ScreensPath(folder), "assets", "app.js")));
    }

    [WindowsFact]
    public void The_folder_acl_on_windows_holds_only_the_current_user()
    {
        var folder = DesktopData.EnsureFolder(Path.Combine(_root, "acl"));
        var security = new System.Security.AccessControl.DirectorySecurity(
            folder, System.Security.AccessControl.AccessControlSections.Access);
        var rules = security.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier));

        Assert.Single(rules);
        var rule = Assert.IsType<System.Security.AccessControl.FileSystemAccessRule>(Assert.Single(rules));
        Assert.Equal(
            System.Security.Principal.WindowsIdentity.GetCurrent().User,
            (System.Security.Principal.SecurityIdentifier)rule.IdentityReference);
    }
}
