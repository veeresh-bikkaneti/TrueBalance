using Microsoft.Data.Sqlite;

namespace TrueBalance.Desktop;

/// <summary>Takes the --self-test folder away again, books file included.</summary>
public static class SelfTestCleanup
{
    /// <summary>Deletes the folder. When it cannot, it warns and answers false.</summary>
    public static bool DeleteFolder(string folder, Action<string> warn)
    {
        // A closed SQLite connection goes back to a pool that still holds the books file open,
        // and Windows will not delete an open file. Empty the pool first.
        SqliteConnection.ClearAllPools();

        // The server may let go of a file a moment after it stops, so try a few times.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }

        // The folder name only: a full path carries the Windows user name.
        warn($"Warning: the self-test could not delete its temporary folder {Path.GetFileName(folder)}. " +
            "It holds made-up data only, so you can delete it from your temp folder.");
        return false;
    }
}
