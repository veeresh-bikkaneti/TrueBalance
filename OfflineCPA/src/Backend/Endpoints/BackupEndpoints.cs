using Application.Backups;
using Application.Interfaces;
using Application.Uploads;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Endpoints;

public sealed record SetFolderRequest(string Folder);
public sealed record CheckRequest(string FileName);
public sealed record ReminderRequest(int Days);
public sealed record DismissTipRequest(string Folder);
public sealed record RestoreOpenRequest(string FileName, string Secret, bool Recovery);
public sealed record RestoreOpenFileRequest(string Path, string Secret, bool Recovery);
public sealed record RestoreConfirmRequest(string Confirmation, string? UnlockConfirmation, string? Reason);

/// <summary>
/// Backup routes: make, list, check, folder and reminder settings, the calendar
/// file, and the two restore steps. No route opens a socket, and the backup code
/// takes no HttpClient, INetworkGate or AI dependency. With a server (Postgres)
/// database every route refuses with the server's-own-tools message.
/// </summary>
public sealed class BackupEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddSingleton<RestoreSessionStore>();
        services.AddScoped<MakeBackup>();
        services.AddScoped<ListBackups>();
        services.AddScoped<CheckBackup>();
        services.AddScoped<SetBackupFolder>();
        services.AddScoped<GetBackupStatus>();
        services.AddScoped<SetBackupReminder>();
        services.AddScoped<SnoozeBackupReminder>();
        services.AddScoped<DismissSecondCopyTip>();
        services.AddScoped<OpenRestore>();
        services.AddScoped<ConfirmRestore>();
        services.AddScoped<RemovedEntriesCsv>();
        services.AddScoped<ReminderIcs>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/backups/status", (GetBackupStatus useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () => Results.Ok(await useCase.HandleAsync(ct))))
        .WithName("GetBackupStatus")
        .WithOpenApi();

        app.MapPut("/api/backups/folder", (SetFolderRequest request, SetBackupFolder useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () => Results.Ok(new { folder = await useCase.HandleAsync(request.Folder, ct) })))
        .WithName("SetBackupFolder")
        .WithOpenApi();

        app.MapPost("/api/backups", (MakeBackup useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () => Results.Ok(await useCase.HandleAsync(null, ct))))
        .WithName("MakeBackup")
        .WithOpenApi();

        app.MapGet("/api/backups", (ListBackups useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () => Results.Ok(await useCase.HandleAsync(ct))))
        .WithName("ListBackups")
        .WithOpenApi();

        app.MapPost("/api/backups/check", (CheckRequest request, CheckBackup useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () => Results.Ok(await useCase.HandleAsync(request.FileName, ct))))
        .WithName("CheckBackup")
        .WithOpenApi();

        app.MapPut("/api/backups/reminder", (ReminderRequest request, SetBackupReminder useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () => Results.Ok(new { days = await useCase.HandleAsync(request.Days, ct) })))
        .WithName("SetBackupReminder")
        .WithOpenApi();

        app.MapPost("/api/backups/remind-tomorrow", (SnoozeBackupReminder useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () => Results.Ok(new { remindAfterUtc = await useCase.HandleAsync(ct) })))
        .WithName("SnoozeBackupReminder")
        .WithOpenApi();

        app.MapPost("/api/backups/tip-dismissed", (DismissTipRequest request, DismissSecondCopyTip useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () =>
            {
                await useCase.HandleAsync(request.Folder, ct);
                return Results.Ok(new { dismissed = true });
            }))
        .WithName("DismissSecondCopyTip")
        .WithOpenApi();

        app.MapGet("/api/backups/reminder.ics", (ReminderIcs useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () =>
            {
                var bytes = await useCase.HandleAsync(ct);
                return Results.File(bytes, "text/calendar", ReminderIcs.FileName);
            }))
        .WithName("GetBackupReminderIcs")
        .WithOpenApi();

        app.MapPost("/api/backups/restore/open", (RestoreOpenRequest request, OpenRestore useCase, HttpContext http, CancellationToken ct) =>
            GuardRestore(http, async () => Results.Ok(await useCase.HandleAsync(request.FileName, request.Secret, request.Recovery, ct))))
        .WithName("OpenRestore")
        .WithOpenApi();

        app.MapPost("/api/backups/restore/open-file", (RestoreOpenFileRequest request, OpenRestore useCase, HttpContext http, CancellationToken ct) =>
            GuardRestore(http, async () => Results.Ok(await useCase.HandleFileAsync(request.Path, request.Secret, request.Recovery, ct))))
        .WithName("OpenRestoreFile")
        .WithOpenApi();

        app.MapGet("/api/backups/restore/{id}/removed-entries.csv", (string id, RemovedEntriesCsv useCase, HttpContext http, CancellationToken ct) =>
            Guard(http, async () =>
            {
                var bytes = await useCase.HandleAsync(id, ct);
                return Results.File(bytes, "text/csv", "removed-entries.csv");
            }))
        .WithName("GetRemovedEntriesCsv")
        .WithOpenApi();

        app.MapPost("/api/backups/restore/{id}/confirm", (string id, RestoreConfirmRequest request, ConfirmRestore useCase, HttpContext http, CancellationToken ct) =>
            GuardRestore(http, async () => Results.Ok(await useCase.HandleAsync(id, request.Confirmation, request.UnlockConfirmation, request.Reason, ct))))
        .WithName("ConfirmRestore")
        .WithOpenApi();
    }

    /// <summary>
    /// The restore routes: with a server database there is no local data folder to restore, and
    /// while an interrupted restore's roll back has not finished a new restore must not start
    /// (it would overwrite the journal the next start still needs).
    /// </summary>
    private static async Task<IResult> GuardRestore(HttpContext http, Func<Task<IResult>> action)
    {
        var backupPaths = http.RequestServices.GetService<IBackupPaths>();
        if (backupPaths is not null
            && Infrastructure.Backups.RestoreJournalRecovery.HasIncompleteRollback(backupPaths))
        {
            return Results.BadRequest(new { error = BackupMessages.RollbackIncomplete });
        }

        return await Guard(http, action);
    }

    /// <summary>With a server database there is no local data folder to back up: refuse with the server's-own-tools message.</summary>
    private static bool IsServerStore(HttpContext http) => http.RequestServices.GetService<IBooksKeyStore>() is null;

    private static async Task<IResult> Guard(HttpContext http, Func<Task<IResult>> action)
    {
        if (IsServerStore(http))
        {
            return Results.BadRequest(new { error = BackupMessages.ServerDatabase });
        }

        try
        {
            return await action();
        }
        catch (BackupConflictException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (BackupException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (VaultException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }
}
