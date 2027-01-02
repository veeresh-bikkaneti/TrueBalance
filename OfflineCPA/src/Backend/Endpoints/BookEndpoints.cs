using Application.Charts;
using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Endpoints;

public sealed record SetupBooksRequest(string Kind, int? TaxYear = null, string? BusinessName = null);

public sealed record BasisRequest(string? Basis);

public sealed class BookEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<GetBookSettings>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/books/settings", async ([FromServices] GetBookSettings useCase, CancellationToken cancellationToken) =>
            Results.Ok(await useCase.ExecuteAsync(cancellationToken)))
            .WithName("GetBookSettings")
            .WithOpenApi();

        app.MapPut("/api/books/basis", async (BasisRequest request, [FromServices] IBookSettingsStore store, CancellationToken ct) =>
        {
            var basis = request.Basis?.Trim().ToLowerInvariant();
            if (basis is not ("cash" or "accrual"))
                return Results.BadRequest(new { error = "Basis must be cash or accrual." });
            var book = await store.GetAsync(ct);
            if (book is null)
                return Results.Conflict(new { error = "Set up your books first." });
            book.AccountingBasis = basis;
            await store.SaveAsync(book, ct);
            return Results.Ok(new { basis });
        })
            .WithName("SetAccountingBasis")
            .WithOpenApi();

        app.MapPost("/api/books/setup", async (SetupBooksRequest request, HttpContext http, IChartOfAccountsSeeder seeder, IBookSettingsStore store, IPiiMasker masker, CancellationToken ct) =>
        {
            // While an interrupted restore's roll back has not finished, creating new books is refused.
            var backupPaths = http.RequestServices.GetService<Application.Backups.IBackupPaths>();
            if (backupPaths is not null
                && Infrastructure.Backups.RestoreJournalRecovery.HasIncompleteRollback(backupPaths))
            {
                return Results.BadRequest(new { error = Application.Backups.BackupMessages.RollbackIncomplete });
            }

            if (!seeder.SupportedKinds.Contains(request.Kind, StringComparer.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { error = masker.Mask($"Unknown books kind '{request.Kind}'. Supported kinds: {string.Join(", ", seeder.SupportedKinds)}.") });
            }

            // The name is the owner's own words, so a refusal never repeats it back.
            var businessName = (request.BusinessName ?? string.Empty).Trim();
            if (businessName.Length > MaxBusinessNameLength)
            {
                return Results.BadRequest(new { error = $"Keep the business name to {MaxBusinessNameLength} characters or fewer." });
            }

            // TD-109: a second setup with another kind would keep the old kind, rename the business and add the other chart's accounts.
            var existing = await store.GetAsync(ct);
            if (existing is not null && !string.IsNullOrEmpty(existing.Chart)
                && !string.Equals(existing.Chart, request.Kind.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Results.Conflict(new { error = "These books are already set up as a different kind. To change the kind, make new books." });
            }

            try
            {
                var added = await seeder.SeedAsync(request.Kind, request.TaxYear);
                var book = await store.GetAsync(ct);
                if (book is not null && !string.Equals(book.BusinessName, businessName, StringComparison.Ordinal))
                {
                    book.BusinessName = businessName;
                    await store.SaveAsync(book, ct);
                }

                return Results.Ok(new { kind = request.Kind.Trim().ToLowerInvariant(), accountsAdded = added });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return ApiErrors.Map(masker, ex);
            }
        })
        .WithName("SetupBooks")
        .WithOpenApi();
    }

    /// <summary>Long enough for a real trading name, short enough to stay in a title or a report header.</summary>
    public const int MaxBusinessNameLength = 120;
}
