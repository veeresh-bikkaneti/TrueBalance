using Application.Expenses;
using Application.Imports;
using Application.Interfaces;
using Domain.Enums;
using Domain.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record UpdateExpenseRequest(Guid? CategoryAccountId, string? Purpose, PersonalCardChoice? PersonalCardChoice,
    Guid? CreditAccountId, PaidWith? PaidWith);

/// <summary>
/// Posting an expense can also link its entry (or the matched one) to a vendor for the 1099 summary,
/// and can file it under several categories as one balanced entry.
/// </summary>
public sealed record PostExpenseRequest(Guid? VendorId = null, IReadOnlyList<SplitLine>? SplitLines = null);

/// <summary>
/// The expenses routes: list, update (category, purpose, the personal-card choice) and post one as a
/// balanced ledger entry. Masked text only; "Unlock the books first." while locked.
/// </summary>
public sealed class ExpenseEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<GetExpenses>();
        services.TryAddScoped<UpdateExpense>();
        services.TryAddScoped<PostExpense>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/expenses", async (GetExpenses useCase, IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker, () => useCase.HandleAsync(ct))).WithName("GetExpenses");

        app.MapPut("/api/expenses/{id:guid}", async (Guid id, UpdateExpenseRequest request, UpdateExpense useCase,
                IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker,
                () => useCase.HandleAsync(new UpdateExpenseCommand(id, request.CategoryAccountId, request.Purpose,
                    request.PersonalCardChoice, request.CreditAccountId, request.PaidWith), ct))).WithName("UpdateExpense");

        app.MapPost("/api/expenses/{id:guid}/post", async (Guid id, PostExpenseRequest? request, PostExpense useCase,
                IPiiMasker masker, CancellationToken ct)
            => await MileageEndpoints.RunAsync(masker,
                () => useCase.HandleAsync(id, ct, request?.VendorId, request?.SplitLines))).WithName("PostExpense");
    }
}
