using Application.GuidedMoney;
using Application.Interfaces;
using Application.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>What the Pay sales tax screen sends. <c>Amount</c> is the tax part only.</summary>
public sealed record SalesTaxPaymentRequest(DateOnly DatePaid, string Period, string? PaidTo, decimal Amount, decimal LateFee,
    Guid? FeeAccountId, Guid PaidFromAccountId, EntryChoice? Entry);

/// <summary>What the Split a card payout screen sends. <c>BankAmount</c> is the net deposit; the parts must add up to it.</summary>
public sealed record CardPayoutRequest(DateOnly Date, decimal BankAmount, decimal GrossSales, decimal ProcessorFee,
    decimal SalesTax, Guid SalesAccountId, Guid BankAccountId, EntryChoice? Entry);

/// <summary>BG-377 and BG-379: the guided Pay sales tax and Split a card payout flows. Later guided money flows add their routes beside these.</summary>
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
        services.TryAddScoped<GetCardPayout>();
        services.TryAddScoped<PreviewCardPayout>();
        services.TryAddScoped<RecordCardPayout>();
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

        app.MapGet("/api/guided/card-payouts", async (GetCardPayout useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.GetAsync(ct)))
            .WithName("GetCardPayout");

        app.MapPost("/api/guided/card-payouts/preview", async (CardPayoutRequest request, PreviewCardPayout useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewCardPayout");

        app.MapPost("/api/guided/card-payouts", async (CardPayoutRequest request, RecordCardPayout useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordCardPayout");
    }

    private static SalesTaxPaymentInput ToInput(SalesTaxPaymentRequest r) =>
        new(r.DatePaid, r.Period, r.PaidTo, r.Amount, r.LateFee, r.FeeAccountId, r.PaidFromAccountId, r.Entry);

    private static CardPayoutInput ToInput(CardPayoutRequest r) =>
        new(r.Date, r.BankAmount, r.GrossSales, r.ProcessorFee, r.SalesTax, r.SalesAccountId, r.BankAccountId, r.Entry);
}
