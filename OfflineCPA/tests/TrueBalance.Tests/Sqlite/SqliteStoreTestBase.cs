using Application.Interfaces;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// In-memory books key for store tests. The real DPAPI adapter is covered by
/// BooksKeyStoreTests, which run on this Windows machine.
/// </summary>
public sealed class TestBooksKeyStore : IBooksKeyStore
{
    private byte[]? _key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);

    public TestBooksKeyStore()
    {
    }

    public TestBooksKeyStore(byte[] key) => _key = key;

    public byte[]? GetKey() => _key?.ToArray();

    public void RewrapWithVault()
    {
    }

    public void Forget()
    {
        if (_key is null)
        {
            return;
        }

        System.Security.Cryptography.CryptographicOperations.ZeroMemory(_key);
        _key = null;
    }
}

public abstract class SqliteStoreTestBase : IDisposable
{
    protected readonly string Root = Directory.CreateTempSubdirectory("tb-sqlite-").FullName;
    protected string DatabasePath => Path.Combine(Root, "truebalance.db");
    protected string BooksKeyPath => Path.Combine(Root, "truebalance.bookskey");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(Root, recursive: true);
    }

    protected ServiceProvider Provider(IBooksKeyStore? keys = null)
    {
        var services = new ServiceCollection();
        services.AddEncryptedSqliteStore(DatabasePath, keys ?? new TestBooksKeyStore());
        return services.BuildServiceProvider();
    }

    protected sealed class Scope : IDisposable
    {
        private readonly IServiceScope _scope;

        public Scope(ServiceProvider provider) => _scope = provider.CreateScope();

        public OfflineCPADbContext Db => _scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();

        public void Dispose() => _scope.Dispose();
    }
}
