namespace Infrastructure.Data;

/// <summary>
/// The absolute path of the encrypted books database file, registered when the
/// store is set up, so other adapters (backups) can find the app's data folder
/// without hard-coding host paths.
/// </summary>
public sealed record BooksDatabaseLocation(string DatabasePath);
