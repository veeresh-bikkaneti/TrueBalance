using Backend.Hosting;

namespace TrueBalance.Tests.Hosting;

/// <summary>
/// A chosen data folder must build the host on every OS. The fingerprint key used to be DPAPI-only
/// whenever a folder was set, so on Linux the host threw PlatformNotSupportedException during startup.
/// </summary>
public sealed class DataFolderHostTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"tb-host-{Guid.NewGuid():N}");

    public void Dispose()
    {
        // The books file stays open in SQLite's pool after the host is disposed.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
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

    [Fact]
    public void A_chosen_data_folder_builds_the_host_on_every_platform()
    {
        using var app = BackendHost.Build(Array.Empty<string>(), HostMode.Server, Path.Combine(_root, "books"));

        Assert.NotNull(app);
    }
}
