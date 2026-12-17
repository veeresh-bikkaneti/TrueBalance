namespace TrueBalance.Tests;

/// <summary>
/// A fact that needs Windows (DPAPI, the desktop host). Off Windows it shows as
/// SKIPPED in the test report, so a skipped check is never counted as a pass.
/// </summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Needs Windows; the Windows CI job runs it.";
        }
    }
}
