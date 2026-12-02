using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Sqlite;

public sealed class EncryptedSqliteKeyTests : SqliteStoreTestBase
{
    // Contract item 10c: a wrong books key cannot open the file.
    [Fact]
    public async Task Opening_the_file_with_a_wrong_key_fails()
    {
        using (var provider = Provider())
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            db.AddRange(LedgerTestData.YearPeriod(), LedgerTestData.Checking(), LedgerTestData.Expense());
            await db.SaveChangesAsync();
        }

        using var wrong = Provider(new TestBooksKeyStore());
        using var wrongScope = new Scope(wrong);

        Assert.ThrowsAny<System.Data.Common.DbException>(() => wrongScope.Db);
    }

    // Contract item 10c: a plain, encryption-unaware connection cannot open it either.
    [Fact]
    public async Task Opening_the_file_with_a_plain_unencrypted_connection_fails()
    {
        using (var provider = Provider())
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            db.AddRange(LedgerTestData.YearPeriod());
            await db.SaveChangesAsync();
        }

        await using var plain = new SqliteConnection("Data Source=" + DatabasePath + ";Pooling=False");
        await plain.OpenAsync();
        using var command = plain.CreateCommand();
        command.CommandText = "select count(*) from sqlite_master";

        await Assert.ThrowsAnyAsync<SqliteException>(() => command.ExecuteScalarAsync());
    }

    // Contract item 10g: the registration method registers the SQLite provider.
    [Fact]
    public void The_registration_method_registers_the_sqlite_provider()
    {
        using var provider = Provider();

        using (var scope = provider.CreateScope())
        {
            var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<SqliteOfflineCPADbContext>>();
            Assert.NotNull(options.FindExtension<global::Microsoft.EntityFrameworkCore.Sqlite.Infrastructure.Internal.SqliteOptionsExtension>());
        }

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            Assert.IsType<SqliteOfflineCPADbContext>(db);
            Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", db.Database.ProviderName);
        }
    }
}
