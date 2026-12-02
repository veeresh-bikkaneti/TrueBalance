using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Infrastructure.Data.Sqlite;

/// <summary>
/// The books database on one encrypted SQLite file. Money columns stay TEXT:
/// with the Postgres column types (numeric(18,2)) a SQLite column would have
/// NUMERIC affinity and could coerce decimal values to REAL, which keeps only
/// about 15.95 significant decimal digits (SQLite datatype3 documentation,
/// https://www.sqlite.org/datatype3.html) [High 2/2]. EF Core's SQLite provider
/// stores decimal as TEXT by default for the same reason. Decimal math never
/// runs in SQL: the store adapters materialize first.
/// </summary>
public class SqliteOfflineCPADbContext : OfflineCPADbContext
{
    public SqliteOfflineCPADbContext(DbContextOptions<SqliteOfflineCPADbContext> options)
        : base(AsBaseOptions(options))
    {
    }

    // The base context's constructor wants DbContextOptions<OfflineCPADbContext>;
    // the extensions (provider, connection string, interceptors) carry no
    // context type, so they are copied into options typed for the base.
    private static DbContextOptions<OfflineCPADbContext> AsBaseOptions(
        DbContextOptions<SqliteOfflineCPADbContext> options)
    {
        return new DbContextOptions<OfflineCPADbContext>(options.Extensions.ToDictionary(e => e.GetType(), e => e));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // The Postgres model pins numeric(18,2)/numeric(10,1); on SQLite that
        // column type would mean NUMERIC affinity and REAL coercion of money.
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
        {
            if (property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?))
            {
                property.SetColumnType("TEXT");
            }
        }
    }
}
