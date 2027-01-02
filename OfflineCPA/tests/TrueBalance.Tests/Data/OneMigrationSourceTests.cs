using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TrueBalance.Tests.Data;

/// <summary>
/// ADR 0012. SQLite stays the default. Postgres scripts come from the EF folder
/// OfflineCPA/src/Infrastructure/Migrations. The encrypted SQLite store migrates from its own
/// folder, so new work lands in both. A third Migrations directory fails this test.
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

    /// <summary>
    /// TD-097: the encrypted store migrates from its own folder, so a migration written for one store
    /// needs a twin with the same name in the other. The timestamps differ on purpose (ADR 0012).
    /// </summary>
    [Fact]
    public void Every_migration_has_a_twin_with_the_same_name_in_the_other_folder()
    {
        var src = SrcRoot();
        var sqlite = MigrationIds(Path.Combine(src, "Infrastructure", "Data", "Sqlite", "Migrations"));
        // The SQLite store began with one InitialCreate that already held everything the EF folder had by then.
        var start = sqlite[0];
        var ef = MigrationIds(Path.Combine(src, "Infrastructure", "Migrations"))
            .Where(id => string.CompareOrdinal(id, start) > 0);

        Assert.Equal(ef.Select(NameOf), sqlite.Skip(1).Select(NameOf));
    }

    private static List<string> MigrationIds(string folder) => Directory.GetFiles(folder, "*.cs")
        .Select(file => Path.GetFileNameWithoutExtension(file))
        .Where(id => !id.EndsWith(".Designer", StringComparison.Ordinal) && !id.EndsWith("ModelSnapshot", StringComparison.Ordinal))
        .OrderBy(id => id, StringComparer.Ordinal)
        .ToList();

    private static string NameOf(string id) => id[(id.IndexOf('_', StringComparison.Ordinal) + 1)..];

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
