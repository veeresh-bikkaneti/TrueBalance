using Microsoft.Data.Sqlite;
using TrueBalance.Tests.Ledger;
using Xunit.Abstractions;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// The books file is created the way the app opens SQLite. The first 16 bytes must not be
/// the plaintext header. Source: https://utelle.github.io/SQLite3MultipleCiphers/
/// (ChaCha20-Poly1305 is the library default).
/// </summary>
public sealed class BooksHeaderBytesTests(ITestOutputHelper output) : SqliteStoreTestBase
{
    [Fact]
    public async Task The_books_file_does_not_start_with_the_plaintext_sqlite_header()
    {
        using (var provider = Provider())
        using (var scope = new Scope(provider))
        {
            scope.Db.Add(LedgerTestData.YearPeriod());
            await scope.Db.SaveChangesAsync();
        }

        SqliteConnection.ClearAllPools();
        var header = new byte[16];
        await using (var stream = File.OpenRead(DatabasePath))
        {
            Assert.Equal(16, await stream.ReadAsync(header));
        }

        var plain = "SQLite format 3\0"u8.ToArray();
        var hex = Convert.ToHexString(header);
        output.WriteLine(hex);
        if (header.AsSpan().SequenceEqual(plain))
        {
            Assert.Fail("plaintext header " + hex);
        }

        Assert.NotEqual(Convert.ToHexString(plain), hex);
    }
}
