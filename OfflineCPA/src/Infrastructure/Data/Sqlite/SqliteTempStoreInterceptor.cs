using System.Security.Cryptography;
using Application.Interfaces;
using Application.Uploads;
using SQLitePCL;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Infrastructure.Data.Sqlite;

/// <summary>
/// Applies the books key and the temp-store setting to every connection.
/// On .NET 8 the connection string's Password keyword cannot be used: the
/// package's own README notes that SQLite's behavior changed with version
/// 3.48.0 and the keyword only works again with .NET 10
/// (SQLite3MC.PCLRaw.bundle 2.7.1 README.md, "Note" under cipher examples)
/// [High 2/2]. The key is therefore set through the library's sqlite3_key
/// API, the README's documented low-level path, right after the connection
/// opens and before any page is read.
/// </summary>
public sealed class SqliteTempStoreInterceptor : DbConnectionInterceptor
{
    private readonly IBooksKeyStore _keys;

    public SqliteTempStoreInterceptor(IBooksKeyStore keys) => _keys = keys;

    public override void ConnectionOpened(global::System.Data.Common.DbConnection connection, ConnectionEndEventData eventData)
        => KeyAndConfigure(connection);

    public override Task ConnectionOpenedAsync(
        global::System.Data.Common.DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        KeyAndConfigure(connection);
        return Task.CompletedTask;
    }

    private void KeyAndConfigure(global::System.Data.Common.DbConnection connection)
    {
        var key = _keys.GetKey() ?? throw new VaultLockedException();
        try
        {
            var handle = ((global::Microsoft.Data.Sqlite.SqliteConnection)connection).Handle;
            if (SQLitePCL.raw.sqlite3_key(handle, key) != 0)
            {
                throw new VaultException("The books database key was rejected.");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA temp_store = MEMORY";
        command.ExecuteNonQuery();
    }
}
