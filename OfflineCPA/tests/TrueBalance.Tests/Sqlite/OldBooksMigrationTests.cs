using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// TD-087 on a real v1.0.0 books file, in the store the app actually ships (encrypted SQLite):
/// a book written before the PaperLeftOut migration opens on the new build, account 3000 becomes
/// Starting balances, every other kind is left as it was, and the old paper starts not left out.
/// </summary>
public sealed class OldBooksMigrationTests : SqliteStoreTestBase
{
    /// <summary>The last migration a v1.0.0 book has on the encrypted SQLite store.</summary>
    private const string LastV100Migration = "20261220115818_PaperIsDuplicate";

    private static readonly Guid EquityId = Guid.NewGuid();
    private static readonly Guid SecondEquityId = Guid.NewGuid();
    private static readonly Guid CheckingId = Guid.NewGuid();
    private static readonly Guid OldPaperId = Guid.NewGuid();

    [Fact]
    public async Task V1_0_0_books_open_on_the_new_build_with_3000_relabelled_and_the_old_paper_not_left_out()
    {
        var keys = new TestBooksKeyStore();

        // 1. A v1.0.0 books file: every migration up to the one before PaperLeftOut, then rows.
        var provider = Provider(keys);
        var interceptor = provider.GetRequiredService<SqliteTempStoreInterceptor>();
        var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
            .UseSqlite("Data Source=" + DatabasePath)
            .AddInterceptors(interceptor)
            .Options;
        await using (var old = new SqliteOfflineCPADbContext(options))
        {
            await old.Database.GetService<IMigrator>().MigrateAsync(LastV100Migration);
            await SeedV100BookAsync(old);
            Assert.Equal(3, await CountAsync(old, "Accounts"));
            Assert.DoesNotContain("LeftOutOnPurpose", await ColumnsAsync(old, "PaperRecords"));
        }
        await provider.DisposeAsync();

        // 2. The app's normal startup migration: the same file opened by the current store.
        using (var provider2 = Provider(keys))
        using (var scope = new Scope(provider2))
        {
            var db = scope.Db;

            Assert.Equal(3, await db.Accounts.CountAsync());

            // 3000 is relabelled, and 12 is StartingBalances, the ordinal the backfill writes.
            var equity = await db.Accounts.SingleAsync(a => a.Code == "3000");
            Assert.Equal(AccountKind.StartingBalances, equity.Kind);
            Assert.Equal(12, (int)AccountKind.StartingBalances);

            // Every other account keeps the kind it had: one still not sure, one still a bank.
            Assert.Null((await db.Accounts.SingleAsync(a => a.Code == "3100")).Kind);
            Assert.Equal(AccountKind.Bank, (await db.Accounts.SingleAsync(a => a.Code == "1000")).Kind);

            // The paper written before the migration exists, and is not left out on purpose.
            var paper = await db.PaperRecords.SingleAsync();
            Assert.False(paper.LeftOutOnPurpose);
            Assert.Equal("january.csv", paper.FileName);

            // TD-046: a trip written before trip types keeps its meaning.
            var trip = await db.MileageLog.SingleAsync();
            Assert.False(trip.IsCommuting);
            Assert.True(trip.IsBusiness);

            // TD-083: an old book gets the Part IV table, empty.
            Assert.Equal(0, await db.VehicleAnswers.CountAsync());
            // TD-084: and the Part III table, empty.
            Assert.Equal(0, await db.CostOfGoodsAnswers.CountAsync());
            // TD-044: vendors can be read with the new tax columns.
            Assert.All(await db.Vendors.ToListAsync(), v => Assert.Equal(Domain.Enums.VendorBusinessType.NotKnown, v.BusinessType));
        }
    }

    /// <summary>One sole-proprietor book as v1.0.0 wrote it: 3000 with no kind, and one added paper.</summary>
    private static async Task SeedV100BookAsync(OfflineCPADbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "Accounts" ("Id","Name","Code","Type","IsMeals","IsActive","Kind") VALUES
              ('{0}','Owner Equity','3000',3,0,1,NULL),
              ('{1}','Owner Contributions','3100',3,0,1,NULL),
              ('{2}','Checking','1000',0,0,1,0);
            """.Replace("{0}", EquityId.ToString()).Replace("{1}", SecondEquityId.ToString())
               .Replace("{2}", CheckingId.ToString()));

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "PaperRecords"
              ("Id","FileName","Format","ReadStage","MaskStage","IdentifyStage","LayoutStage","ReadyStage",
               "SuggestedScore","SuggestedEvidenceJson","KindId","Status","CreatedUtc") VALUES
              ('{0}','january.csv',0,2,2,2,2,2,94,'[]','statement','Ready','2026-01-31 10:00:00');
            """.Replace("{0}", OldPaperId.ToString()));

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "MileageLog"
              ("Id","Date","Purpose","Miles","StartOdometer","EndOdometer","Destination","StartingPoint","Vehicle","IsPersonal") VALUES
              ('5f0c1c39-6a0e-4a55-9a0c-0d9e3a1b7f11','2026-01-05','Sample errand','4.5','0.0','0.0','Sample supplier','Shop','Van 1',0);
            """);
    }

    private static async Task<long> CountAsync(OfflineCPADbContext db, string table)
    {
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    /// <summary>The column names on one table, read the way the migration sees them.</summary>
    private static async Task<List<string>> ColumnsAsync(OfflineCPADbContext db, string table)
    {
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info('{table}')";
            var names = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                names.Add(reader.GetString(1));
            return names;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
