namespace Backend.Hosting;

/// <summary>Which front door the host serves: the console server (Docker and
/// development) or the Windows app's own window.</summary>
public enum HostMode
{
    /// <summary>Today's console server: Postgres when configured, folder watcher on.</summary>
    Server,

    /// <summary>The Windows app: per-user data folder, no console, no folder watcher.</summary>
    Desktop,
}
