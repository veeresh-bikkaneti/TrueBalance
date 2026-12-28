using Microsoft.Data.Sqlite;

namespace TrueBalance.Desktop;

/// <summary>Removes the self-test's throwaway folder, and says so plainly when it cannot.</summary>
public static class SelfTestCleanup
{
    public static void DeleteFolder(string folder, TextWriter warnings, Action<string>? delete = null)
    {
        delete ??= static path => Directory.Delete(path, recursive: true);

        // A pooled connection keeps truebalance.db open after the host stops.
        SqliteConnection.ClearAllPools();

        // The server may let go of a file a moment after it stops, so try a few times.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    delete(folder);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }

        // The folder's name only: its full path holds the Windows user name.
        warnings.WriteLine(
            $"Warning: the self-test folder {Path.GetFileName(folder)} could not be deleted. Delete it from your temp folder.");
    }
}
