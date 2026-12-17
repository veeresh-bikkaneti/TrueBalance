namespace Infrastructure.Services;

/// <summary>
/// The folder that holds the seed charts (Seed) and the tax maps (tax-maps). Beside the
/// program by default. The desktop app has one file and no loose folders, so it unpacks
/// these from inside the exe and points this at the unpacked copy before the host builds.
/// </summary>
public static class ContentFolder
{
    public static string Root { get; set; } = AppContext.BaseDirectory;
}
