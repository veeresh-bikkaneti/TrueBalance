using Microsoft.Data.Sqlite;
using TrueBalance.Desktop;

namespace TrueBalance.Tests.Desktop;

/// <summary>
/// The self-test tidies up after itself. Windows only: Linux happily deletes a file that is
/// still open, so these would pass there without proving a thing.
/// </summary>
public sealed class SelfTestCleanupTests : IDisposable
{
    private readonly string _folder = AppFolders.SelfTestFolder(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private readonly List<string> _warnings = new();

    public SelfTestCleanupTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [WindowsFact]
    public void A_books_file_held_by_the_connection_pool_is_deleted()
    {
        // Closed, but the pool keeps the handle. This is what left truebalance.db behind.
        using (var connection = new SqliteConnection($"Data Source={Path.Combine(_folder, "truebalance.db")}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE fake (id INTEGER)";
            command.ExecuteNonQuery();
        }

        Assert.True(SelfTestCleanup.DeleteFolder(_folder, _warnings.Add));
        Assert.False(Directory.Exists(_folder));
        Assert.Empty(_warnings);
    }

    [WindowsFact]
    public void A_folder_that_cannot_be_deleted_prints_one_warning_without_the_full_path()
    {
        using var held = new FileStream(Path.Combine(_folder, "held.txt"), FileMode.Create, FileAccess.Write, FileShare.None);

        Assert.False(SelfTestCleanup.DeleteFolder(_folder, _warnings.Add));
        var warning = Assert.Single(_warnings);
        Assert.Contains(Path.GetFileName(_folder), warning);
        Assert.DoesNotContain(_folder, warning);
    }
}
