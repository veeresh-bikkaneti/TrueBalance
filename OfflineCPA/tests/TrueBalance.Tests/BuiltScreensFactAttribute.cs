namespace TrueBalance.Tests;

/// <summary>
/// A fact that reads the built screens. A machine that never ran the screens build has no
/// artefact, so the fact shows as SKIPPED instead of passing with nothing checked; the
/// job that builds the screens runs it for real.
/// </summary>
public sealed class BuiltScreensFactAttribute : FactAttribute
{
    public BuiltScreensFactAttribute()
    {
        if (!BuiltScreensExist())
        {
            Skip = "The screens are not built in this checkout; the job that builds them runs this.";
        }
    }

    private static bool BuiltScreensExist()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            return false;
        }

        return Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "frontend", "dist", "assets"));
    }
}
