using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Interfaces;
using Application.Ledger;
using Backend.Configuration;
using Backend.Endpoints;
using Backend.Extensions;
using Backend.Security;
using Backend.Services;
using Domain.Entities;
using Domain.Ledger;
using Infrastructure;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Infrastructure.Options;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Backend.Hosting;

/// <summary>
/// The one host builder both front doors call: the console server
/// (<see cref="HostMode.Server"/>) and the Windows app's window
/// (<see cref="HostMode.Desktop"/>). Every middleware, its order and the PII
/// log filter are identical in both modes; only the paths, the log sink and
/// the folder watcher differ.
/// </summary>
public static class BackendHost
{
    /// <summary>
    /// The one enum naming policy for the whole API (BG-134): every enum on the wire is a
    /// camelCase string. BackendHost.Build calls this; a host built by hand calls it too.
    /// </summary>
    public static IServiceCollection AddWireEnumPolicy(this IServiceCollection services)
        => services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

    /// <param name="overrideServices">Tests only: runs after every registration, so a test can swap a service such as IClock.</param>
    public static WebApplication Build(string[] args, HostMode mode, string? dataFolder, Action<IServiceCollection>? overrideServices = null)
    {
        if (mode == HostMode.Desktop && string.IsNullOrWhiteSpace(dataFolder))
        {
            throw new ArgumentNullException(nameof(dataFolder), "Desktop mode needs the per-user data folder.");
        }

        DotEnv.Load();

        // The window runs from wherever the exe lives; the content root (and with
        // it the served wwwroot) is the exe's own folder, not the working directory
        // a shortcut or the shell happened to leave behind. It can only be set
        // through WebApplicationOptions, not builder.WebHost, which .NET 8 rejects
        // after the builder exists.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = mode == HostMode.Desktop ? AppContext.BaseDirectory : null,
        });

        // The server listens on loopback only, never on another interface. The port comes from configuration,
        // or zero lets the system pick one; the real port is read back once the server has started.
        var localServer = new LocalServerOptions();
        builder.Configuration.GetSection(LocalServerOptions.SectionName).Bind(localServer);
        builder.Services.AddSingleton(localServer);
        builder.Services.AddSingleton(LaunchToken.Generate());
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, localServer.Port));

        builder.Services.AddEndpointsApiExplorer();
#if DEBUG
        builder.Services.AddSwaggerGen();
#endif
        builder.Services.AddSecureErrorHandling();

        // One enum policy for the whole API (BG-134): every enum on the wire is a camelCase
        // string, set here once. The per-enum JsonConverter attributes were removed because
        // they overrode this policy with PascalCase (Done, NeedsYou, Csv) while the frontend
        // compared camelCase, and the frontend tests mocked camelCase, so CI stayed green while
        // the paper inbox was dead. WireEnumContractTests holds this policy against the shared
        // fixture the frontend tests import. Enum reads stay case-insensitive, so older
        // clients posting PascalCase names still bind. Hosts built by hand (tests) call the
        // same extension so the policy cannot drift between hosts.
        builder.Services.AddWireEnumPolicy();

        // Every log line passes the PII masker before it reaches a sink, so a
        // developer mistake cannot leak a raw account number into the logs.
        // Desktop mode shows no console: its only sink is one rolling file in
        // the data folder, at Warning and above, kept for seven days.
        builder.Logging.ClearProviders();
        if (mode == HostMode.Desktop)
        {
            var logsFolder = DesktopData.LogsFolder(dataFolder!);
            builder.Logging.Services.AddSingleton<ILoggerProvider>(sp => new PiiRedactionLoggerProvider(
                new RollingFileLoggerProvider(logsFolder),
                sp.GetRequiredService<IPiiMasker>()));
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
        }
        else
        {
            builder.Logging.Services.AddSingleton<ILoggerProvider>(sp => new PiiRedactionLoggerProvider(
                new ConsoleLoggerProvider(sp.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>()),
                sp.GetRequiredService<IPiiMasker>()));
            if (dataFolder is not null)
            {
                // A chosen data folder keeps its own log file too, so QA finds every log in one place.
                var logsFolder = DesktopData.LogsFolder(dataFolder);
                builder.Logging.Services.AddSingleton<ILoggerProvider>(sp => new PiiRedactionLoggerProvider(
                    new RollingFileLoggerProvider(logsFolder),
                    sp.GetRequiredService<IPiiMasker>()));
            }
        }

        // The framework's request log writes the query string, so only its warnings are kept.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

        var usePostgresStore = ConfigureStore(builder, dataFolder);

        // Configure Services. Adapters register themselves: each adapter folder in
        // Infrastructure has one module class, found by convention, so adding an
        // adapter needs no edit here.
        builder.Services.AddInfrastructureAdapterModules();
        // Route groups register themselves the same way, one module class each.
        builder.Services.AddEndpointModules();
        if (mode == HostMode.Server)
        {
            // Step 3's input-folder watcher belongs to Server mode; the window replaces it.
            builder.Services.AddHostedService<LocalFileProcessorService>();
        }

        builder.Services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        builder.Services.AddScoped<CreateDraftEntry>();
        builder.Services.AddScoped<PostEntry>();
        builder.Services.AddScoped<ReverseEntry>();
        builder.Services.AddScoped<LockPeriod>();
        builder.Services.AddScoped<CloseYear>();
        builder.Services.AddScoped<ReopenPeriod>();
        builder.Services.AddScoped<ReopenYear>();
        builder.Services.AddScoped<ListPeriods>();
        builder.Services.AddScoped<GetAuditLog>();
        builder.Services.AddScoped<GetAccountBalances>();
        builder.Services.AddScoped<GetChartAccounts>();
        builder.Services.AddScoped<Application.Imports.QueueImport>();
        builder.Services.AddScoped<Application.Imports.ImportStatement>();
        builder.Services.AddScoped<Application.Imports.SaveCsvProfile>();
        builder.Services.AddScoped<Application.Imports.PreviewCsvLayout>();
        builder.Services.AddScoped<Application.Imports.GetStagedAmountDirection>();
        builder.Services.AddScoped<Application.Imports.ApplyStagedAmountDirection>();
        builder.Services.AddScoped<Application.Papers.PaperCopies>();
        builder.Services.AddScoped<Application.Ledger.DiscardStagedBatch>();
        builder.Services.AddScoped<PostStagedRow>();
        builder.Services.AddSingleton<Application.Imports.ImportReviewMemory>();
        builder.Services.AddScoped<Application.Imports.ImportReview>();
        builder.Services.AddScoped<Application.Ledger.SplitStagedRow>();
        builder.Services.AddScoped<Application.Imports.MatchStagedRow>();
        builder.Services.Configure<UploadOptions>(builder.Configuration.GetSection(UploadOptions.SectionName));
        builder.Services.Configure<PiiOptions>(builder.Configuration.GetSection(PiiOptions.SectionName));
        builder.Services.Configure<ExportOptions>(builder.Configuration.GetSection(ExportOptions.SectionName));
        if (dataFolder is not null)
        {
            // Every path the app writes lives under the data folder, created for
            // the current user only, and on Windows the fingerprint key file is DPAPI-wrapped,
            // so a copied data folder cannot be used to work tokens back into numbers.
            // Elsewhere DPAPI does not exist, so the key is the plain owner-only file.
            // Desktop mode and Server mode with --data-folder both take this path.
            DesktopData.EnsureFolder(dataFolder);
            builder.Services.PostConfigure<UploadOptions>(options => options.Directory = DesktopData.UploadsFolder(dataFolder));
            builder.Services.PostConfigure<PiiOptions>(options =>
            {
                options.FingerprintKeyPath = DesktopData.FingerprintKeyFile(dataFolder);
                options.ProtectKeyFile = OperatingSystem.IsWindows();
            });
        }
        else
        {
            // Anchor the fingerprint key to the app content root, not the process
            // working directory, so the key lands in one predictable, git-ignored place
            // no matter how the backend is started.
            builder.Services.PostConfigure<PiiOptions>(options =>
            {
                options.FingerprintKeyPath = Path.IsPathRooted(options.FingerprintKeyPath)
                    ? options.FingerprintKeyPath
                    : Path.Combine(builder.Environment.ContentRootPath, options.FingerprintKeyPath);
            });
        }

        // Keep uploads in memory: the framework would otherwise spill a large request
        // body to a plain temporary file before the vault can encrypt it.
        builder.Services.AddOptions<Microsoft.AspNetCore.Http.Features.FormOptions>()
            .Configure<IOptions<UploadOptions>>((form, uploads) =>
            {
                var limit = uploads.Value.MaxBytes + 1024 * 1024;
                form.MultipartBodyLengthLimit = limit;
                form.MemoryBufferThreshold = (int)Math.Min(limit, int.MaxValue);
            });
        // No IAiAssist implementation is registered: the app ships offline and AI is
        // an opt-in integration; any future implementation receives tokenized text
        // from the PII layer, never raw values.

        // No CORS policy is registered: only the app's own pages may call the server.

        overrideServices?.Invoke(builder.Services);
        var app = builder.Build();

        // Before the vault or the database opens: roll back an interrupted restore from its
        // swap journal, then sweep leftover staging folders. Never blocks startup.
        var backupPaths = app.Services.GetService<Application.Backups.IBackupPaths>();
        if (backupPaths is not null)
        {
            Infrastructure.Backups.RestoreJournalRecovery.RecoverAtStartup(backupPaths, app.Logger);
        }

        app.Lifetime.ApplicationStarted.Register(() =>
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
            if (address is not null)
            {
                localServer.Port = new Uri(address).Port;
            }
        });

        Infrastructure.Pii.PiiStartup.WarnIfKeyGenerated(app.Services.GetRequiredService<IPiiMasker>(), app.Logger);

#if DEBUG
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }
#endif

        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<LocalRequestGuardMiddleware>();
        app.UseSecureErrorHandling();

        // Endpoints
        app.MapUploadEndpoints();

        app.MapEndpointModules();
        app.MapLedgerEndpoints();
        app.MapImportEndpoints();

        // The built screens, when a wwwroot exists (publish copies the frontend build in).
        app.UseShellScreens();

        if (mode == HostMode.Server && usePostgresStore)
        {
            // Auto-migrate on startup for ease of deployment — only for the
            // Postgres store. The encrypted SQLite store migrates when the
            // books first open; at startup its key may be vault-sealed and
            // locked, and that must not stop the host from starting.
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
                db.Database.Migrate();
                // Same catch-up as the SQLite open path. Skip when setup has not run.
                var settings = db.BookSettings.SingleOrDefault();
                if (settings is not null)
                {
                    var seeder = scope.ServiceProvider.GetRequiredService<IChartOfAccountsSeeder>();
                    Task.Run(() => seeder.SeedAsync(settings.Chart, settings.TaxYear)).GetAwaiter().GetResult();
                }
            }
        }

        return app;
    }

    /// <summary>
    /// Picks the store in one place, so nothing else knows which store it got:
    /// a configured connection string means Postgres, as today; otherwise the
    /// encrypted SQLite file under the data folder when one is set (Desktop, or
    /// Server with --data-folder) or the content root's data folder (Server).
    /// Returns true when Postgres was registered.
    /// </summary>
    private static bool ConfigureStore(WebApplicationBuilder builder, string? dataFolder)
    {
        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            builder.Services.AddDbContext<OfflineCPADbContext>(options =>
                options.UseNpgsql(connectionString));
            return true;
        }

        var databasePath = dataFolder is not null
            ? DesktopData.DatabaseFile(dataFolder)
            : Path.Combine(builder.Environment.ContentRootPath, "data", "truebalance.db");
        builder.Services.AddEncryptedSqliteStore(databasePath);
        return false;
    }
}
