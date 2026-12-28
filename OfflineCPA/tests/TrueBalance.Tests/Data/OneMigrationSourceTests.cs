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

    // TD-097: the SQLite history folder is frozen. A new migration goes in the one EF folder only.
    private static readonly string[] FrozenSqliteHistory =
    [
        "20261202172330_InitialCreate", "20261203023147_PaperTemplates", "20261203125100_TripsAndExpenses",
        "20261203175831_Release2", "20261203190404_BackupSettings", "20261212185354_JournalEntryReference", "20261217191005_AccountingBasis",
        "20261217205259_PayrollRecords", "20261218014314_BusinessName", "20261219025230_AccountKind",
        "20261220115818_PaperIsDuplicate", "20261220214421_PaperLeftOut", "20261222235453_PaperLeftOutReason",
        "20261225203135_TripCommuting", "20261225204404_VehicleAnswers", "20261225212049_VendorTaxFields",
        "20261227120751_CostOfGoodsAnswers", "20261227140457_ImportBatchFileName", "20261227190511_DropStoredTaxIds",
        "20261227190527_PurgeStoredTaxIds",
    ];

    [Fact]
    public void The_sqlite_history_folder_takes_no_new_migrations_and_every_entry_is_in_the_one_folder()
    {
        var src = SrcRoot();
        var history = Path.Combine(src, "Infrastructure", "Data", "Sqlite", "Migrations");
        var canonical = Path.Combine(src, "Infrastructure", "Migrations");
        static string[] MigrationNames(string folder) => Directory.GetFiles(folder, "*.cs")
            .Select(Path.GetFileName)
            .Where(f => f is not null && !f.EndsWith(".Designer.cs", StringComparison.Ordinal) && !f.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
            .Select(f => f![..^3])
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        var historyNames = MigrationNames(history);
        Assert.Equal(FrozenSqliteHistory.OrderBy(n => n, StringComparer.Ordinal), historyNames);
        // The ids differ on purpose (ADR 0012), so each entry is matched by its name after the timestamp.
        static string Suffix(string name) => name[(name.IndexOf('_', StringComparison.Ordinal) + 1)..];
        var canonicalSuffixes = MigrationNames(canonical).Select(Suffix).ToHashSet(StringComparer.Ordinal);
        Assert.All(historyNames.Select(Suffix), suffix => Assert.Contains(suffix, canonicalSuffixes));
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
