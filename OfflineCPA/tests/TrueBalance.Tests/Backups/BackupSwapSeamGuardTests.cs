namespace TrueBalance.Tests.Backups;

/// <summary>
/// BG-017 guard. The restore swap has static crash hooks that some tests set on purpose. A test
/// that confirms a restore while another class holds a hook gets "Nothing was restored", and only
/// on a busy machine. Every test file that confirms a restore or touches a hook must sit in the
/// "BackupSwapSeams" collection, so xunit never runs two of them at once.
/// </summary>
public class BackupSwapSeamGuardTests
{
    private const string CollectionAttribute = "[Collection(\"BackupSwapSeams\")]";

    // What marks a file as one that confirms a restore or sets a hook.
    private static readonly string[] Markers =
    {
        "AfterMoveHook", "UndoMoveHook", "AfterSummariesMatchHook", "AfterFinalCheckPassedHook",
        ".ConfirmRestore(", "/confirm",
    };

    [Fact]
    public void Every_test_file_that_confirms_a_restore_or_sets_a_swap_hook_shares_one_collection()
    {
        var folder = TestsFolder();
        var outside = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .Where(file => Path.GetFileName(file) is not ("BackupHarness.cs" or "BackupSwapSeamGuardTests.cs"))
            .Select(file => (file, text: File.ReadAllText(file)))
            .Where(item => Markers.Any(marker => item.text.Contains(marker, StringComparison.Ordinal)))
            .Where(item => !item.text.Contains(CollectionAttribute, StringComparison.Ordinal))
            .Select(item => Path.GetRelativePath(folder, item.file))
            .ToArray();

        Assert.Empty(outside);
    }

    [Fact]
    public void The_guard_finds_the_restore_test_files_it_is_meant_to_watch()
    {
        var folder = TestsFolder();
        var watched = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .Count(file => File.ReadAllText(file).Contains(CollectionAttribute, StringComparison.Ordinal));

        // RestoreTests, RestoreFixTests, RestoreFix2Tests and RestoreUnlockEndpointTests today.
        Assert.True(watched >= 4, $"Only {watched} files carry the collection; the scan may be looking in the wrong place.");
    }

    private static bool IsBuildOutput(string file) =>
        file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

    private static string TestsFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "OfflineCPA", "tests", "TrueBalance.Tests");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("OfflineCPA/tests/TrueBalance.Tests was not found from the test output folder.");
    }
}
