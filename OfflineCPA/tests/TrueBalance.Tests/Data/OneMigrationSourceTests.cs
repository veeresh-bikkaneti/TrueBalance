using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TrueBalance.Tests.Data;

/// <summary>
/// ADR 0012. SQLite stays the default. Postgres scripts come from the one EF folder
/// OfflineCPA/src/Infrastructure/Migrations. A new Migrations directory fails this test.
/// The provider-specific SQLite history folder is the one already applied on disk.
/// </summary>
public sealed class OneMigrationSourceTests
{
    [Fact]
    public void Sqlite_and_npgsql_list_the_same_ids_from_the_one_migration_folder()
    {
        var src = SrcRoot();
        var folders = Directory.GetDirectories(src, "Migrations", SearchOption.AllDirectories)
            .Select(Path.GetFullPath)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var canonical = Path.GetFullPath(Path.Combine(src, "Infrastructure", "Migrations"));
        var sqliteHistory = Path.GetFullPath(Path.Combine(src, "Infrastructure", "Data", "Sqlite", "Migrations"));
        Assert.Contains(canonical, folders);
        Assert.Equal(2, folders.Count);
        Assert.Contains(sqliteHistory, folders);

        var assembly = typeof(OfflineCPADbContext).Assembly.GetName().Name;
        using var sqlite = new OfflineCPADbContext(new DbContextOptionsBuilder<OfflineCPADbContext>()
            .UseSqlite("Data Source=:memory:", builder => builder.MigrationsAssembly(assembly))
            .Options);
        using var npgsql = new OfflineCPADbContext(new DbContextOptionsBuilder<OfflineCPADbContext>()
            .UseNpgsql(
                "Host=127.0.0.1;Database=unused;Username=unused;Password=unused",
                builder => builder.MigrationsAssembly(assembly))
            .Options);

        var sqliteIds = sqlite.Database.GetMigrations().ToList();
        var npgsqlIds = npgsql.Database.GetMigrations().ToList();
        Assert.NotEmpty(npgsqlIds);
        Assert.Equal(npgsqlIds, sqliteIds);
    }

    private static string SrcRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "OfflineCPA", "src");
            if (Directory.Exists(Path.Combine(candidate, "Infrastructure", "Migrations")))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("OfflineCPA/src was not found.");
    }
}
