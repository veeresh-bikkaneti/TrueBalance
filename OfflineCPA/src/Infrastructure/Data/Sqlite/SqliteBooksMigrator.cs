using Application.Interfaces;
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
                var db = scope.ServiceProvider.GetRequiredService<SqliteOfflineCPADbContext>();
                db.Database.Migrate();
                // Missing seed rows land on open. No settings yet means setup has not run.
                var settings = db.BookSettings.SingleOrDefault();
                if (settings is null)
                {
                    return;
                }

                var seeder = scope.ServiceProvider.GetRequiredService<IChartOfAccountsSeeder>();
                // The open can be on a UI thread. SeedAsync must not resume there.
                Task.Run(() => seeder.SeedAsync(settings.Chart, settings.TaxYear)).GetAwaiter().GetResult();
            }
            catch
            {
                _migrated = false;
                throw;
            }
        }
    }
}
