using Application.Interfaces;
using Application.Ledger;
using Application.Recurring;
using Domain.Entities;
using Domain.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record SaveRecurringRequest(
    string Payee, bool MoneyIn, decimal Amount, Guid CategoryAccountId,
    Guid MoneyAccountId, string Frequency, DateOnly? FirstDate = null, DateOnly? NextDate = null);

public sealed record PostRecurringRequest(
    string PeriodKey, DateOnly Date, decimal Amount, Guid MoneyAccountId,
    Guid CategoryAccountId, string? Purpose, Guid? VendorId, EntryChoice Entry);

public sealed record SkipRecurringRequest(string PeriodKey, DateOnly? DueDate = null);

public sealed record UpdateOccurrenceRequest(
    DateOnly Date, decimal Amount, Guid MoneyAccountId, Guid CategoryAccountId,
    string? Purpose, Guid? VendorId, EntryChoice? Entry = null);

public sealed record MoveCategoryRuleRequest(bool Up);

/// <summary>TD-094: repeating entries and ordered category rules.</summary>
public sealed class RecurringEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<BookLinking>();
        services.TryAddScoped<RecurringUseCases>();
        services.TryAddScoped<CategoryRuleUseCases>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/recurring", async (RecurringUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.GetOverviewAsync(ct))).WithName("GetRecurring");

        app.MapPost("/api/recurring", async (SaveRecurringRequest request, RecurringUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.CreateAsync(ToCommand(request), ct))).WithName("CreateRecurring");

        app.MapPut("/api/recurring/{id:guid}", async (Guid id, SaveRecurringRequest request, RecurringUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.UpdateAsync(id, ToCommand(request), ct))).WithName("UpdateRecurring");

        app.MapPost("/api/recurring/{id:guid}/stop", async (Guid id, RecurringUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCases.StopAsync(id, ct);
                return new { stopped = true, id };
            })).WithName("StopRecurring");

        app.MapPost("/api/recurring/{id:guid}/post", async (Guid id, PostRecurringRequest request,
                RecurringUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                var (entryId, occurrenceId) = await useCases.PostAsync(new PostRecurringCommand(
                    id, request.PeriodKey, request.Date, request.Amount, request.MoneyAccountId,
                    request.CategoryAccountId, request.Purpose, request.VendorId, request.Entry), ct);
                return new { entryId, occurrenceId };
            })).WithName("PostRecurring");

        app.MapPost("/api/recurring/{id:guid}/skip", async (Guid id, SkipRecurringRequest request,
                RecurringUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.SkipAsync(id, request.PeriodKey, request.DueDate, ct)))
            .WithName("SkipRecurring");

        app.MapPut("/api/recurring/occurrences/{id:guid}", async (Guid id, UpdateOccurrenceRequest request,
                RecurringUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                var (occurrenceId, entryId, state) = await useCases.UpdateOccurrenceAsync(
                    new UpdateRecurringOccurrenceCommand(id, request.Date, request.Amount, request.MoneyAccountId,
                        request.CategoryAccountId, request.Purpose, request.VendorId, request.Entry), ct);
                return new { occurrenceId, entryId, state };
            })).WithName("UpdateRecurringOccurrence");

        app.MapDelete("/api/recurring/occurrences/{id:guid}", async (Guid id, RecurringUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCases.DeleteOccurrenceAsync(id, ct);
                return new { removed = id };
            })).WithName("DeleteRecurringOccurrence");

        app.MapGet("/api/category-rules", async (CategoryRuleUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.ListAsync(ct))).WithName("GetCategoryRules");

        app.MapPost("/api/category-rules", async (SaveCategoryRuleCommand request, CategoryRuleUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.CreateAsync(request, ct))).WithName("CreateCategoryRule");

        app.MapPut("/api/category-rules/{id:guid}", async (Guid id, SaveCategoryRuleCommand request,
                CategoryRuleUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.UpdateAsync(id, request, ct))).WithName("UpdateCategoryRule");

        app.MapDelete("/api/category-rules/{id:guid}", async (Guid id, CategoryRuleUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCases.DeleteAsync(id, ct);
                return new { deleted = id };
            })).WithName("DeleteCategoryRule");

        app.MapPost("/api/category-rules/{id:guid}/move", async (Guid id, MoveCategoryRuleRequest request,
                CategoryRuleUseCases useCases, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCases.MoveAsync(id, request.Up, ct))).WithName("MoveCategoryRule");

        app.MapGet("/api/category-rules/suggest", async (string? payee, bool moneyIn, CategoryRuleUseCases useCases,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunResultAsync(masker, async () =>
            {
                var suggestion = await useCases.SuggestAsync(payee, moneyIn, ct);
                return suggestion is null
                    ? Results.Content("null", "application/json")
                    : Results.Ok(suggestion);
            }))
            .WithName("SuggestCategoryRule");
    }

    private static SaveRecurringEntryCommand ToCommand(SaveRecurringRequest request)
    {
        if (!Enum.TryParse<RecurringFrequency>(request.Frequency, ignoreCase: true, out var frequency)
            || !Enum.IsDefined(frequency))
            throw new LedgerRuleException("Pick weekly, monthly, or yearly.");
        var firstDate = request.NextDate ?? request.FirstDate
            ?? throw new LedgerRuleException("Pick a first date.");
        return new SaveRecurringEntryCommand(
            request.Payee, request.MoneyIn, request.Amount, request.CategoryAccountId,
            request.MoneyAccountId, frequency, firstDate);
    }
}
