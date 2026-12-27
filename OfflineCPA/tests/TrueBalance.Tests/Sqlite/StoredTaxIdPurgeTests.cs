using System.Data.Common;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// TD-045 on an older books file in the encrypted store: opening it deletes the sealed tax IDs and
/// their fingerprints and leaves no freed page behind that still holds them.
/// </summary>
public sealed class StoredTaxIdPurgeTests : SqliteStoreTestBase
{
    private const string LastMigrationBefore = "20261227140457_ImportBatchFileName";

    [Fact]
    public async Task Older_books_lose_the_sealed_tax_id_and_keep_the_last_four_and_W9_date()
    {
        var keys = new TestBooksKeyStore();
        var provider = Provider(keys);
        var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
            .UseSqlite("Data Source=" + DatabasePath)
            .AddInterceptors(provider.GetRequiredService<SqliteTempStoreInterceptor>())
            .Options;
        await using (var old = new SqliteOfflineCPADbContext(options))
        {
            await old.Database.GetService<IMigrator>().MigrateAsync(LastMigrationBefore);
            // A large blob, so dropping it frees whole pages.
            await old.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Vendors" ("Id","Name","Issue1099","BusinessType","PaymentKind","IsAttorney","W9ReceivedOn",
                                       "TaxIdKind","TaxIdLastFour","TaxIdFingerprint","EncryptedTaxId")
                VALUES ('5F0C1C39-6A0E-4A55-9A0C-0D9E3A1B7F12','Sample Supply Co',1,0,0,0,'2026-01-05',
                        'ein','4821','abcdef0123456789',zeroblob(65536));
                """);
        }
        SqliteConnection.ClearAllPools();
        await provider.DisposeAsync();

        using var current = Provider(keys);
        using var scope = new Scope(current);
        var vendor = await scope.Db.Vendors.SingleAsync();
        Assert.Equal("4821", vendor.TaxIdLastFour);
        Assert.Equal(new DateOnly(2026, 1, 5), vendor.W9ReceivedOn);

        var connection = scope.Db.Database.GetDbConnection();
        await scope.Db.Database.OpenConnectionAsync();
        var columns = await ReadAsync(connection, "SELECT name FROM pragma_table_info('Vendors')");
        Assert.DoesNotContain("EncryptedTaxId", columns);
        Assert.DoesNotContain("TaxIdFingerprint", columns);
        Assert.Equal(["0"], await ReadAsync(connection, "PRAGMA freelist_count"));
        // The log was emptied after the rewrite; only the migration's own history row follows it.
        var wal = new FileInfo(DatabasePath + "-wal");
        Assert.True(!wal.Exists || wal.Length < 65536, $"the write-ahead log still holds {wal.Length} bytes");
    }

    private static async Task<List<string>> ReadAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) values.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        return values;
    }
}
