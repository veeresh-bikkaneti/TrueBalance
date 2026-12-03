using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// The Release2 migration applied to an encrypted SQLite database (the store
/// resolves the context through <c>AddEncryptedSqliteStore</c>, which migrates
/// on first open): Periods gains LockedAtUtc and VendorPayments exists with a
/// unique index on LedgerEntryId.
/// </summary>
public sealed class Release2MigrationTests : SqliteStoreTestBase
{
    [Fact]
    public async Task Release2_adds_LockedAtUtc_and_VendorPayments_to_the_encrypted_database()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var db = scope.Db;

        var migrationIds = await ScalarStringsAsync(db,
            "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId");
        Assert.Contains(migrationIds, id => id.EndsWith("_Release2", StringComparison.Ordinal));

        var periodColumns = await ScalarStringsAsync(db, "PRAGMA table_info('Periods')");
        Assert.Contains(periodColumns, c => c.Split('|').Contains("LockedAtUtc"));

        var tables = await ScalarStringsAsync(db,
            "SELECT name FROM sqlite_master WHERE type = 'table'");
        Assert.Contains(tables, c => c.Split('|').Contains("VendorPayments"));

        // index_list rows are (seq, name, unique, origin, partial); a unique index on LedgerEntryId.
        var indexes = await ScalarStringsAsync(db, "PRAGMA index_list('VendorPayments')");
        var uniqueIndexNames = indexes
            .Select(i => i.Split('|'))
            .Where(parts => parts.Length >= 3 && parts[2] == "1")
            .Select(parts => parts[1])
            .ToList();
        Assert.NotEmpty(uniqueIndexNames);
        var uniqueOnEntry = false;
        foreach (var name in uniqueIndexNames)
        {
            var columns = await ScalarStringsAsync(db, $"PRAGMA index_info('{name}')");
            if (columns.Any(c => c.Split('|').Contains("LedgerEntryId")))
            {
                uniqueOnEntry = true;
            }
        }
        Assert.True(uniqueOnEntry, "VendorPayments needs a unique index on LedgerEntryId.");

        // Foreign keys: every link points at a real vendor and a real entry, restrict on delete.
        var fks = await ScalarStringsAsync(db, "PRAGMA foreign_key_list('VendorPayments')");
        Assert.Contains(fks, f => f.Split('|').Contains("Vendors") && f.Split('|').Contains("RESTRICT"));
        Assert.Contains(fks, f => f.Split('|').Contains("JournalEntries") && f.Split('|').Contains("RESTRICT"));
    }

    [Fact]
    public async Task LockedAtUtc_and_VendorPayments_round_trip_through_the_encrypted_file()
    {
        Guid paymentId;
        var lockedAt = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        // One key for both opens: a fresh Provider() would generate a new random
        // key and the file would not decrypt.
        var keys = new TestBooksKeyStore();
        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            var period = Domain.Entities.Period.Create("Fake Period 2026",
                new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            // The link's foreign keys point at a real vendor and a real entry.
            var vendor = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 7", Issue1099 = true };
            var checking = LedgerTestData.Checking();
            var expense = LedgerTestData.Expense();
            var entry = LedgerTestData.PostedEntry(period, 100m);
            period.Lock(lockedAt);
            var payment = VendorPayment.Create(vendor.Id, entry.Id, PaidBy.Card, lockedAt);
            paymentId = payment.Id;
            db.AddRange(period, vendor, checking, expense, entry, payment);
            await db.SaveChangesAsync();
        }

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            var period = await db.Periods.SingleAsync();
            Assert.Equal(lockedAt, period.LockedAtUtc);
            Assert.True(period.IsLocked);

            var payment = await db.VendorPayments.SingleAsync(p => p.Id == paymentId);
            Assert.Equal(PaidBy.Card, payment.PaidBy);
            Assert.Equal(lockedAt, payment.LinkedAtUtc);

            // The raw column stores the enum as text, not an int.
            var rawRows = await ScalarStringsAsync(db, "SELECT Id || '=' || PaidBy FROM VendorPayments");
            Assert.Contains(rawRows, r => r.Equals(paymentId + "=Card", StringComparison.OrdinalIgnoreCase));
        }
    }

    private static async Task<List<string>> ScalarStringsAsync(OfflineCPADbContext db, string sql)
    {
        var connection = db.Database.GetDbConnection();
        var wasOpen = connection.State == System.Data.ConnectionState.Open;
        if (!wasOpen)
        {
            await db.Database.OpenConnectionAsync();
        }
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            var results = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                // PRAGMA table_info/index_list return one value per row in the first
                // couple of columns; join the row so no column position is assumed.
                var cells = new List<string>();
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    cells.Add(reader.IsDBNull(i) ? string.Empty : reader.GetValue(i).ToString() ?? string.Empty);
                }
                results.Add(string.Join("|", cells));
            }
            return results;
        }
        finally
        {
            if (!wasOpen)
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
