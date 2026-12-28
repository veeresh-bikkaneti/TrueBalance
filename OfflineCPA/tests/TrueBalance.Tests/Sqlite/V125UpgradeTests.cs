using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// TD-097: books made by v1.2.5 open on this build, and every table and column this build reads is there.
/// The encrypted store only runs the migrations in Data/Sqlite/Migrations. Forget that half of a
/// migration pair and the app asks for a column nobody ever added. This test is the one that notices.
/// </summary>
public sealed class V125UpgradeTests : SqliteStoreTestBase
{
    /// <summary>The last migration a v1.2.5 book has on the encrypted SQLite store.</summary>
    private const string LastV125Migration = "20261227190527_PurgeStoredTaxIds";

    [Fact]
    public async Task V1_2_5_books_open_with_every_column_this_build_reads()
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
            await old.Database.GetService<IMigrator>().MigrateAsync(LastV125Migration);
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
