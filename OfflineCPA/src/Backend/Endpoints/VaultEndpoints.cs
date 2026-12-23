using System.Globalization;
using Application.Interfaces;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Backend.Endpoints;

public sealed record UnlockRequest(string Passphrase);
public sealed record ChangePassphraseRequest(string CurrentPassphrase, string NewPassphrase);
public sealed record RecoveryCodeRequest(string Passphrase);
public sealed record RecoverRequest(string RecoveryCode, string NewPassphrase);
/// <summary>BG-010: a purge names its year; a missing year picks the oldest locked one.</summary>
public sealed record PurgeRequest(int? Year = null, bool Confirm = false);
public sealed record SetupVaultRequest(string Passphrase);
public sealed record RotateKeyRequest(string Passphrase);

/// <summary>Vault routes. No log line holds a passphrase, a recovery code or a key.</summary>
public sealed class VaultEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        // BG-010: a purge names a locked year, so it asks the ledger's own use case for the list.
        services.AddScoped<Application.Ledger.GetLockedYears>();
        services.AddScoped<PurgeOriginals>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/vault/status", (HttpContext http, [FromServices] IVaultControl vault) =>
        {
            var backupPaths = http.RequestServices.GetService<Application.Backups.IBackupPaths>();
            var rollbackIncomplete = backupPaths is not null
                && Infrastructure.Backups.RestoreJournalRecovery.HasIncompleteRollback(backupPaths);
            return Results.Ok(new { created = vault.Created, unlocked = vault.Unlocked, rollbackIncomplete });
        });

        app.MapPost("/api/vault/setup", async (SetupVaultRequest request, HttpContext http, [FromServices] IVaultControl vault, CancellationToken ct) =>
        {
            // While an interrupted restore's roll back has not finished, first-run setup is refused.
            if (RefusesRollbackIncomplete(http, out var refused))
            {
                return refused;
            }

            try
            {
                await vault.SetupAsync(request.Passphrase, ct);
                // The vault now has its data key: the books database key is
                // sealed with it and the machine-wrapped copy is deleted.
                // Server mode has the same store whenever it runs on SQLite;
                // with Postgres there is no books key store.
                http.RequestServices.GetService<IBooksKeyStore>()?.RewrapWithVault();
                return Results.Ok(new { created = true, unlocked = true });
            }
            catch (VaultException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapPost("/api/vault/lock", (HttpContext http, [FromServices] IVaultControl vault) =>
        {
            vault.Lock();
            // The books database key follows the vault key down, and no pooled
            // connection may outlive the lock. Server mode has the same store
            // whenever it runs on SQLite; with Postgres there is none.
            http.RequestServices.GetService<IBooksKeyStore>()?.Forget();
            return Results.Ok(new { created = vault.Created, unlocked = vault.Unlocked });
        });

        app.MapPost("/api/vault/unlock", async (UnlockRequest request, HttpContext http, [FromServices] IVaultControl vault, [FromServices] IWrongTryThrottle throttle, CancellationToken ct) =>
            await TryAsync(throttle, recovery: false, async () =>
            {
                if (RefusesRollbackIncomplete(http, out var refused))
                {
                    return refused;
                }

                var encrypted = await vault.UnlockAsync(request.Passphrase, ct);
                // A vault is unlocked, so if the setup re-wrap failed (disk
                // full, crash) the books key seal finishes right here.
                http.RequestServices.GetService<IBooksKeyStore>()?.RewrapWithVault();
                return Results.Ok(new { unlocked = true, plainFilesEncrypted = encrypted });
            }));

        app.MapPost("/api/vault/change-passphrase", async (ChangePassphraseRequest request, HttpContext http, [FromServices] IVaultControl vault, [FromServices] IWrongTryThrottle throttle, CancellationToken ct) =>
            await TryAsync(throttle, recovery: false, async () =>
            {
                await vault.ChangePassphraseAsync(request.CurrentPassphrase, request.NewPassphrase, ct);
                await MarkPassphraseChangedAsync(http, ct);
                return Results.Ok(new { changed = true });
            }));

        // The only response that ever holds the code. The JSON body keeps other web pages from replacing it.
        app.MapPost("/api/vault/recovery-code", async (RecoveryCodeRequest request, HttpResponse response, [FromServices] IVaultControl vault, [FromServices] IWrongTryThrottle throttle, CancellationToken ct) =>
            await TryAsync(throttle, recovery: false, async () =>
            {
                response.Headers.CacheControl = "no-store";
                return Results.Ok(new { recoveryCode = await vault.CreateRecoveryCodeAsync(request.Passphrase, ct) });
            }));

        app.MapPost("/api/vault/recover", async (RecoverRequest request, HttpContext http, [FromServices] IVaultControl vault, [FromServices] IWrongTryThrottle throttle, CancellationToken ct) =>
            await TryAsync(throttle, recovery: true, async () =>
            {
                if (RefusesRollbackIncomplete(http, out var refused))
                {
                    return refused;
                }

                var encrypted = await vault.RecoverAsync(request.RecoveryCode, request.NewPassphrase, ct);
                await MarkPassphraseChangedAsync(http, ct);
                return Results.Ok(new { unlocked = true, plainFilesEncrypted = encrypted, makeNewCode = true });
            }));

        app.MapPost("/api/vault/processed-originals", async (HttpContext http, [FromServices] IVaultControl vault, CancellationToken ct) =>
        {
            if (vault is not Infrastructure.Vault.EncryptedFileVault files)
            {
                return Results.BadRequest(new { error = "This build has no file vault." });
            }

            try
            {
                var report = await files.SweepProcessedOriginalsAsync(ct);
                await AppendVaultAuditAsync(http, Domain.Enums.LedgerAction.ProcessedOriginalsSwept, "processed plain copies checked", ct);
                return Results.Ok(new { count = report.Count, sentence = report.Sentence });
            }
            catch (VaultException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapPost("/api/vault/rotate-key", async (RotateKeyRequest request, HttpContext http, [FromServices] IVaultControl vault, [FromServices] IWrongTryThrottle throttle, CancellationToken ct) =>
            await TryAsync(throttle, recovery: false, async () =>
            {
                if (vault is not Infrastructure.Vault.EncryptedFileVault files)
                {
                    return Results.BadRequest(new { error = "This build has no file vault." });
                }

                var store = http.RequestServices.GetService<IBooksKeyStore>();
                var plain = store?.GetKey();
                try
                {
                    var sentence = await files.RotateDataKeyAsync(request.Passphrase, ct);
                    if (plain is not null && store is Infrastructure.BooksKeys.BooksKeyStoreBase books)
                    {
                        books.SealWithCurrentVault(plain);
                    }

                    await AppendVaultAuditAsync(http, Domain.Enums.LedgerAction.DataKeyRotated, "data key rotated", ct);
                    return Results.Ok(new { sentence });
                }
                finally
                {
                    if (plain is not null)
                    {
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(plain);
                    }
                }
            }));

        app.MapPost("/api/vault/purge-originals", async (PurgeRequest request, [FromServices] PurgeOriginals purge, CancellationToken ct) =>
        {
            try
            {
                var result = await purge.HandleAsync(request.Year, request.Confirm, ct);
                return result.Purged ? Results.Ok(result) : Results.BadRequest(result);
            }
            catch (VaultException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (LedgerRuleException ex)
            {
                // BG-010: a year that is not locked, or no locked year at all, is a plain sentence.
                return Results.BadRequest(new { error = ex.Message });
            }
        });
    }

    private static async Task AppendVaultAuditAsync(HttpContext http, Domain.Enums.LedgerAction action, string details, CancellationToken ct)
    {
        try
        {
            var ledger = http.RequestServices.GetService<ILedgerStore>();
            var clock = http.RequestServices.GetService<IClock>();
            if (ledger is null || clock is null)
            {
                return;
            }

            await ledger.AppendAuditAsync(LedgerAuditRecord.For(
                action, action.ToEventName(), "local", clock.UtcNow, details: details), ct);
            await ledger.SaveChangesAsync(ct);
        }
        catch (Exception)
        {
            http.RequestServices.GetService<ILogger<VaultEndpoints>>()?.LogWarning("The vault audit row could not be saved.");
        }
    }

    /// <summary>Records the passphrase change so the Backups tab can say older backups open with the old one.</summary>
    private static async Task MarkPassphraseChangedAsync(HttpContext http, CancellationToken ct)
    {
        try
        {
            var settings = http.RequestServices.GetService<IBookSettingsStore>();
            var clock = http.RequestServices.GetService<IClock>();
            if (settings is null || clock is null)
            {
                return;
            }

            var book = await settings.GetAsync(ct);
            if (book is not null)
            {
                book.LastPassphraseChangeAtUtc = clock.UtcNow;
                await settings.SaveAsync(book, ct);
            }
        }
        catch (Exception)
        {
            // The passphrase change already succeeded; the marker write must not turn it into an error. No secret is logged.
            http.RequestServices.GetService<ILogger<VaultEndpoints>>()?.LogWarning("The passphrase-change note could not be saved.");
        }
    }

    /// <summary>
    /// True while an interrupted restore's roll back has not finished: vault setup, unlock and
    /// recovery are refused with the couldn't-finish message until the next start completes it.
    /// </summary>
    private static bool RefusesRollbackIncomplete(HttpContext http, out IResult refused)
    {
        var backupPaths = http.RequestServices.GetService<Application.Backups.IBackupPaths>();
        if (backupPaths is not null
            && Infrastructure.Backups.RestoreJournalRecovery.HasIncompleteRollback(backupPaths))
        {
            refused = Results.BadRequest(new { error = Application.Backups.BackupMessages.RollbackIncomplete });
            return true;
        }

        refused = null!;
        return false;
    }

    /// <summary>Checks the wait first. A wait returns 429 and does not touch the vault.</summary>
    private static async Task<IResult> TryAsync(IWrongTryThrottle throttle, bool recovery, Func<Task<IResult>> action)
    {
        var wait = recovery ? throttle.RecoveryWaitSeconds() : throttle.PassphraseWaitSeconds();
        if (wait is int seconds)
        {
            return Slow(seconds);
        }

        try
        {
            var result = await action();
            if (recovery)
            {
                throttle.RecoverySucceeded();
            }
            else
            {
                throttle.PassphraseSucceeded();
            }

            return result;
        }
        catch (VaultException ex)
        {
            if (recovery)
            {
                throttle.RecoveryFailed();
            }
            else
            {
                throttle.PassphraseFailed();
            }

            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static IResult Slow(int seconds) => new SlowResult(seconds);

    private sealed class SlowResult(int seconds) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            httpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            await httpContext.Response.WriteAsJsonAsync(new { error = WrongTryWait.Message(seconds) });
        }
    }
}
