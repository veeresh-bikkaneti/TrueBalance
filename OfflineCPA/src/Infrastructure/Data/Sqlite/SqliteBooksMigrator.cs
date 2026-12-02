using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Data.Sqlite;

/// <summary>
/// Runs the SQLite migrations the first time the books open, not at process
/// start: while the books are locked the key is unavailable and there is
/// nothing to open or migrate.
/// </summary>
public sealed class SqliteBooksMigrator
{
    private readonly object _gate = new();
    private volatile bool _migrated;

    public void EnsureMigrated(IServiceProvider provider)
    {
        if (_migrated)
        {
            return;
        }

        lock (_gate)
        {
            if (_migrated)
            {
                return;
            }

            _migrated = true;
            try
            {
                using var scope = provider.CreateScope();
                scope.ServiceProvider.GetRequiredService<SqliteOfflineCPADbContext>().Database.Migrate();
            }
            catch
            {
                _migrated = false;
                throw;
            }
        }
    }
}
