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

/// <summary>A fact that reads /proc (Linux only). Elsewhere it shows as SKIPPED.</summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!File.Exists("/proc/net/tcp"))
        {
            Skip = "Needs /proc, which only Linux has; the Linux CI job runs it.";
        }
    }
}
