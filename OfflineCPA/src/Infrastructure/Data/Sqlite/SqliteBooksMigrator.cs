using Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Data.Sqlite;

/// <summary>
/// Runs the SQLite migrations the first time the books open, not at process
/// start: while the books are locked the key is unavailable and there is
/// nothing to open or migrate.
///
/// BG-164: _migrated is set only AFTER Migrate() finishes. The old code set it
/// before, so a concurrent first request (the Shell fires /vault/status and
/// /books/settings together on launch) saw "migrated", skipped the lock and
/// queried a database whose tables did not exist yet — SQLite "no such table"
/// surfaced as a 500 on the setup screen. _migrating guards the recursive
/// Configure -> EnsureMigrated -> CreateScope -> DbContext call. It flows with the
/// work, not the thread: seeding runs on a worker while this thread holds _gate, and
/// a masked log line there loads names from the books, which comes back here. A thread
/// flag made that worker wait on _gate forever. Any other caller still blocks on _gate
/// until the migration completes.
/// </summary>
public sealed class SqliteBooksMigrator
{
    private readonly object _gate = new();
    private volatile bool _migrated;
    private readonly AsyncLocal<bool> _migrating = new();

    public void EnsureMigrated(IServiceProvider provider)
    {
        if (_migrated)
        {
            return;
        }

        // Our own recursion: Configure calls EnsureMigrated, which resolves the
        // DbContext, whose Configure calls EnsureMigrated again. Let that inner call
        // through so the context can construct; the migration runs on it below.
        if (_migrating.Value)
        {
            return;
        }

        lock (_gate)
        {
            if (_migrated)
            {
                return;
            }

            _migrating.Value = true;
            try
            {
                using var scope = provider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<SqliteOfflineCPADbContext>();
                var hadPending = db.Database.GetPendingMigrations().Any();
                db.Database.Migrate();
                // Missing seed rows land on open. No settings yet means setup has not run.
                var settings = db.BookSettings.SingleOrDefault();
                if (settings is not null)
                {
                    var seeder = scope.ServiceProvider.GetRequiredService<IChartOfAccountsSeeder>();
                    // The open can be on a UI thread. SeedAsync must not resume there.
                    Task.Run(() => seeder.SeedAsync(settings.Chart, settings.TaxYear)).GetAwaiter().GetResult();
                }

                if (hadPending)
                {
                    db.Database.ExecuteSqlRaw("PRAGMA wal_checkpoint(TRUNCATE);");
                }

                _migrated = true;
            }
            finally
            {
                _migrating.Value = false;
            }
        }
    }
}
