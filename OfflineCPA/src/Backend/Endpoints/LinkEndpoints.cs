using Application.Interfaces;
using Application.Ledger;
using Application.Links;
using Domain.Entities;
using Domain.Enums;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record InsuranceAnswerRequest(InsuranceAnswer InsuranceAnswer);
public sealed record InsuranceDepositRequest(Guid DepositEntryId);

public sealed class LinkEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<BookLinking>();
        services.TryAddScoped<RecordMoneyIn>();
        services.TryAddScoped<ExpenseInsurance>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/links/candidates", async (Guid accountId, decimal amount, DateOnly date, LinkRole? role,
                BookLinking useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.Candidates(accountId, amount, date, role ?? LinkRole.Origin, ct)))
            .WithName("GetLinkCandidates");
        app.MapPost("/api/money-in", async (MoneyInCommand request, RecordMoneyIn useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.HandleAsync(request, ct))).WithName("RecordMoneyIn");
        app.MapPatch("/api/expenses/{id:guid}", async (Guid id, InsuranceAnswerRequest request, ExpenseInsurance useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.AnswerAsync(id, request.InsuranceAnswer, ct)))
            .WithName("AnswerExpenseInsurance");
        app.MapPost("/api/expenses/{id:guid}/insurance", async (Guid id, InsuranceDepositRequest request, ExpenseInsurance useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.LinkDepositAsync(id, request.DepositEntryId, ct)))
            .WithName("LinkInsuranceDeposit");
    }
}
