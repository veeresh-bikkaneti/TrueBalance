using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Payroll;

/// <summary>
/// The PayrollRecords table reaches the encrypted SQLite file, and a record's gross, net and
/// withholding lines come back unchanged. The store migrates the file when it first opens, so
/// this also proves the new migration was added to the SQLite set.
/// </summary>
public sealed class PayrollStoreTests : SqliteStoreTestBase
{
    private static readonly DateTime Now = new(2026, 2, 1, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task A_payroll_record_and_its_lines_round_trip_through_the_encrypted_file()
    {
        var federal = Guid.NewGuid();
        var medicare = Guid.NewGuid();
        Guid recordId;
        // One key for both opens: a fresh Provider() would make a new random key.
        var keys = new TestBooksKeyStore();

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            Assert.Contains(await TablesAsync(db), t => t == "PayrollRecords");
            Assert.Contains(await TablesAsync(db), t => t == "PayrollWithholdingLines");

            var store = new EfPayrollStore(db);
            var record = PayrollRecord.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), null, "Person A",
                1000m, 700m, Guid.NewGuid(), Guid.NewGuid(), new[]
                {
                    PayrollWithholdingLine.Create(federal, "Federal income tax", 200m, PayrollTaxType.FederalIncome, PayrollSide.Employee, null),
                    PayrollWithholdingLine.Create(medicare, "Medicare", 100m, PayrollTaxType.Medicare, PayrollSide.Employee, null)
                }, Now);
            recordId = record.Id;
            await store.AddAsync(record);
        }

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var store = new EfPayrollStore(scope.Db);

            var saved = await store.FindAsync(recordId);

            Assert.NotNull(saved);
            Assert.Equal(1000m, saved!.Gross);
            Assert.Equal(700m, saved.Net);
            Assert.Equal(300m, saved.Withheld);
            Assert.Equal(2, saved.Withholdings.Count);
            Assert.Equal(200m, saved.Withholdings.Single(l => l.AccountId == federal).Amount);
            Assert.Equal("Medicare", saved.Withholdings.Single(l => l.AccountId == medicare).Label);
            Assert.Null(saved.PostedEntryId);
        }
    }

    /// <summary>The two migration sets are kept in parallel on purpose: both must carry the payroll tables.</summary>
    [Fact]
    public void Both_migration_sets_carry_a_payroll_records_migration()
    {
        var postgres = new DbContextOptionsBuilder<OfflineCPADbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=unused;Username=unused;Password=unused").Options;
        using var postgresContext = new OfflineCPADbContext(postgres);
        Assert.Contains(postgresContext.Database.GetMigrations(),
            id => id.EndsWith("_PayrollRecords", StringComparison.Ordinal));

        var sqlite = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
            .UseSqlite("Data Source=design-time-unused.db").Options;
        using var sqliteContext = new SqliteOfflineCPADbContext(sqlite);
        Assert.Contains(sqliteContext.Database.GetMigrations(),
            id => id.EndsWith("_PayrollRecords", StringComparison.Ordinal));
    }

    private static async Task<List<string>> TablesAsync(OfflineCPADbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var wasOpen = connection.State == System.Data.ConnectionState.Open;
        if (!wasOpen) await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
            var names = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) names.Add(reader.GetString(0));
            return names;
        }
        finally
        {
            if (!wasOpen) await db.Database.CloseConnectionAsync();
        }
    }
}
