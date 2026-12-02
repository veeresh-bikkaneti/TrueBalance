namespace Backend.Security;

/// <summary>Where the local server listens. Bound from the "LocalServer" configuration section.</summary>
public sealed class LocalServerOptions
{
    public const string SectionName = "LocalServer";

    /// <summary>TCP port on 127.0.0.1. Zero lets the system pick a free port at start.</summary>
    public int Port { get; set; }

    /// <summary>
    /// Development only: the Vite dev server origin, such as http://localhost:5173. Empty means none.
    /// Outside the Development environment this value is ignored.
    /// </summary>
    public string? DevServerOrigin { get; set; }
}
