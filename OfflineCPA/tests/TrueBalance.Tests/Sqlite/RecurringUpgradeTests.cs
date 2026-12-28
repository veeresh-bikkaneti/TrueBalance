using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// TD-094: books made on main 9c2dcb5 open on this branch with CategoryRules,
/// RecurringEntries, and RecurringOccurrences present.
/// </summary>
public sealed class RecurringUpgradeTests : SqliteStoreTestBase
{
    private const string LastMainMigration = "20261228114726_HouseholdBooks";

    [Fact]
    public async Task Main_9c2dcb5_books_open_with_recurring_and_category_rules_tables()
    {
        var keys = new TestBooksKeyStore();
        var checking = Guid.NewGuid();

        await using (var provider = Provider(keys))
        {
            var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
                .UseSqlite("Data Source=" + DatabasePath)
                .AddInterceptors(provider.GetRequiredService<SqliteTempStoreInterceptor>())
                .Options;
            await using var old = new SqliteOfflineCPADbContext(options);
            await old.Database.GetService<IMigrator>().MigrateAsync(LastMainMigration);
            await old.Database.ExecuteSqlAsync(
                $"""INSERT INTO "Accounts" ("Id","Name","Code","Type","IsMeals","IsActive","Kind") VALUES ({checking.ToString().ToUpperInvariant()},'Checking','1000',0,0,1,0)""");
        }

        using var current = Provider(keys);
        using var scope = new Scope(current);
        var missing = new List<string>();
        foreach (var table in scope.Db.Model.GetRelationalModel().Tables)
        {
            var onDisk = await scope.Db.Database
                .SqlQuery<string>($"SELECT name AS Value FROM pragma_table_info({table.Name})")
                .ToListAsync();
            missing.AddRange(table.Columns.Where(c => !onDisk.Contains(c.Name)).Select(c => $"{table.Name}.{c.Name}"));
        }

        Assert.Empty(missing);
        Assert.Equal(checking, (await scope.Db.Accounts.SingleAsync(a => a.Code == "1000")).Id);
    }
}
