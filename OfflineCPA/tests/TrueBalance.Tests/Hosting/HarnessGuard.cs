using System.Runtime.CompilerServices;
using Backend.Hosting;

namespace TrueBalance.Tests.Hosting;

/// <summary>
/// The seatbelt for test runs: nothing in this project starts unless TRUEBALANCE_DATA_FOLDER
/// points somewhere that is not your real books. Tests still pick their own folders, one each.
/// </summary>
internal static class HarnessGuard
{
    /// <summary>The reason to refuse, or null when the folder is safe.</summary>
    internal static string? Refusal(string? value, string realFolder)
    {
        const string name = DesktopData.FolderEnvironmentVariable;
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value.Trim()))
        {
            return $"Tests will not start: set {name} to a full path of a throwaway folder.";
        }

        static string Normal(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
        return Normal(value.Trim()).StartsWith(Normal(realFolder), StringComparison.OrdinalIgnoreCase)
            ? $"Tests will not start: {name} points at your real TrueBalance data folder."
            : null;
    }

#pragma warning disable CA2255 // A module initializer is exactly what a test-run seatbelt needs.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Check()
    {
        var refusal = Refusal(Environment.GetEnvironmentVariable(DesktopData.FolderEnvironmentVariable), DesktopData.DefaultFolder);
        if (refusal is not null)
        {
            throw new InvalidOperationException(refusal);
        }
    }
}
