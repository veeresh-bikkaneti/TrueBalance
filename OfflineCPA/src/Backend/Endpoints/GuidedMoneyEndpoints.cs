using Application.GuidedMoney;
using Application.Interfaces;
using Application.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>What the Pay sales tax screen sends. <c>Amount</c> is the tax part only.</summary>
public sealed record SalesTaxPaymentRequest(DateOnly DatePaid, string Period, string? PaidTo, decimal Amount, decimal LateFee,
    Guid? FeeAccountId, Guid PaidFromAccountId, EntryChoice? Entry);

/// <summary>BG-377: the guided Pay sales tax flow. Later guided money flows add their routes beside these.</summary>
public sealed class GuidedMoneyEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<BookLinking>();
        services.TryAddScoped<MoneyEventPosting>();
        services.TryAddScoped<AccountOnFirstUse>();
        services.TryAddScoped<FlowEntryReads>();
        services.TryAddScoped<GetSalesTaxPayment>();
        services.TryAddScoped<PreviewSalesTaxPayment>();
        services.TryAddScoped<RecordSalesTaxPayment>();
        services.TryAddScoped<ListSalesTaxMatches>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/guided/sales-tax", async (GetSalesTaxPayment useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.GetAsync(ct)))
            .WithName("GetSalesTaxPayment");

        app.MapPost("/api/guided/sales-tax/preview", async (SalesTaxPaymentRequest request, PreviewSalesTaxPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewSalesTaxPayment");

        app.MapPost("/api/guided/sales-tax", async (SalesTaxPaymentRequest request, RecordSalesTaxPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordSalesTaxPayment");

        app.MapGet("/api/guided/sales-tax/matches", async (Guid accountId, decimal amount, DateOnly date,
                ListSalesTaxMatches useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.ListAsync(accountId, amount, date, ct)))
            .WithName("ListSalesTaxMatches");
    }

    private static SalesTaxPaymentInput ToInput(SalesTaxPaymentRequest r) =>
        new(r.DatePaid, r.Period, r.PaidTo, r.Amount, r.LateFee, r.FeeAccountId, r.PaidFromAccountId, r.Entry);
}
