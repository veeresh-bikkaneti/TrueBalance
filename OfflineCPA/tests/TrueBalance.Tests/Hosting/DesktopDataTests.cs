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
    public void The_folder_acl_on_windows_holds_only_the_current_user()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // The ACL tightening exists only on Windows.
        }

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
