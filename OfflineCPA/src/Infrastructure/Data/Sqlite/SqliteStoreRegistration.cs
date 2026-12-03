using System.Security.Cryptography;
using Application.Interfaces;
using Application.Uploads;
using Infrastructure.BooksKeys;
using Infrastructure.Vault;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Data.Sqlite;

/// <summary>
/// The one entry point for the encrypted SQLite store. When
/// ConnectionStrings:DefaultConnection is unset the host calls this with the
/// database path it computed; a configured connection string keeps registering
/// Postgres as today.
/// </summary>
public static class SqliteStoreRegistration
{
    /// <summary>
    /// Registers the encrypted SQLite books store. The derived context is
    /// registered so every existing OfflineCPADbContext consumer keeps
    /// working; migrations run when the books first open.
    /// </summary>
    /// <param name="databasePath">Full path of the encrypted SQLite file.</param>
    /// <param name="keyStore">
    /// The books key store to use. When null, the default adapter is created
    /// beside the database: DPAPI-wrapped on Windows, owner-only key file
    /// elsewhere. A test adapter can be passed instead.
    /// </param>
    public static IServiceCollection AddEncryptedSqliteStore(
        this IServiceCollection services,
        string databasePath,
        IBooksKeyStore? keyStore = null)
    {
        var database = Path.GetFullPath(databasePath);
        var directory = Path.GetDirectoryName(database);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        services.AddSingleton(new BooksDatabaseLocation(database));

        var keyPath = Path.Combine(directory ?? ".", Path.GetFileNameWithoutExtension(database) + ".bookskey");

        if (keyStore is null)
        {
            services.AddSingleton<IBooksKeyStore>(sp => CreateKeyStore(keyPath, sp));
        }
        else
        {
            services.AddSingleton(keyStore);
        }

        services.AddSingleton<SqliteBooksMigrator>();
        services.AddSingleton<SqliteTempStoreInterceptor>();
        services.AddDbContext<SqliteOfflineCPADbContext>((sp, options) => Configure(sp, options, database));

        // Consumers resolve OfflineCPADbContext; they all get the SQLite context.
        services.AddScoped<OfflineCPADbContext>(sp => sp.GetRequiredService<SqliteOfflineCPADbContext>());

        return services;
    }

    private static IBooksKeyStore CreateKeyStore(string keyPath, IServiceProvider sp)
    {
        Func<EncryptedFileVault?> vault = () => sp.GetService<EncryptedFileVault>();
        return OperatingSystem.IsWindows()
            ? new DpapiBooksKeyStore(keyPath, vault)
            : new FileBooksKeyStore(keyPath, vault);
    }

    private static void Configure(IServiceProvider sp, DbContextOptionsBuilder options, string database)
    {
        var keys = sp.GetRequiredService<IBooksKeyStore>();

        // While the books are locked, every consumer of the database sees the
        // same "Unlock the books first." error as the rest of the app.
        var key = keys.GetKey() ?? throw new VaultLockedException();

        // Migrations run when the books first open, never at process start.
        sp.GetRequiredService<SqliteBooksMigrator>().EnsureMigrated(sp);

        try
        {
            // The key itself is applied by SqliteTempStoreInterceptor through
            // the library's sqlite3_key API; on .NET 8 the connection string
            // keyword cannot carry it.
            options.UseSqlite("Data Source=" + database);
            options.AddInterceptors(sp.GetRequiredService<SqliteTempStoreInterceptor>());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
