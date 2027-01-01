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

/// <summary>What the Pay a loan screen sends. <c>PaymentAmount</c> is the bank line; pick a loan, or name a new one.
/// <c>InterestAccountCode</c> picks the interest account from the screen's list; null is the default.</summary>
public sealed record LoanPaymentRequest(DateOnly Date, decimal PaymentAmount, decimal InterestAmount, Guid? LoanAccountId,
    string? NewLoanName, Guid BankAccountId, EntryChoice? Entry, string? InterestAccountCode = null);

/// <summary>What the Pay a card screen sends. The whole amount is the payment; it is never split.</summary>
public sealed record CardPaymentRequest(DateOnly Date, decimal Amount, Guid CardAccountId, Guid BankAccountId, EntryChoice? Entry);

/// <summary>What the Record card interest screen sends. <c>StatementDate</c> is the statement's date for the charge.</summary>
public sealed record CardInterestRequest(DateOnly StatementDate, decimal Amount, Guid CardAccountId, EntryChoice? Entry);

/// <summary>BG-377, BG-379 and BG-380: the guided Pay sales tax, Split a card payout, Pay a loan, Pay a card and Record card interest flows.</summary>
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
        services.TryAddScoped<GetLoanPayment>();
        services.TryAddScoped<PreviewLoanPayment>();
        services.TryAddScoped<RecordLoanPayment>();
        services.TryAddScoped<GetCardPayment>();
        services.TryAddScoped<PreviewCardPayment>();
        services.TryAddScoped<RecordCardPayment>();
        services.TryAddScoped<GetCardInterest>();
        services.TryAddScoped<PreviewCardInterest>();
        services.TryAddScoped<RecordCardInterest>();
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

        app.MapGet("/api/guided/loan-payments", async (GetLoanPayment useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.GetAsync(ct)))
            .WithName("GetLoanPayment");

        app.MapPost("/api/guided/loan-payments/preview", async (LoanPaymentRequest request, PreviewLoanPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewLoanPayment");

        app.MapPost("/api/guided/loan-payments", async (LoanPaymentRequest request, RecordLoanPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordLoanPayment");

        app.MapGet("/api/guided/card-payments", async (GetCardPayment useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.GetAsync(ct)))
            .WithName("GetCardPayment");

        app.MapPost("/api/guided/card-payments/preview", async (CardPaymentRequest request, PreviewCardPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewCardPayment");

        app.MapPost("/api/guided/card-payments", async (CardPaymentRequest request, RecordCardPayment useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordCardPayment");

        app.MapGet("/api/guided/card-interest", async (GetCardInterest useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.GetAsync(ct)))
            .WithName("GetCardInterest");

        app.MapPost("/api/guided/card-interest/preview", async (CardInterestRequest request, PreviewCardInterest useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewCardInterest");

        app.MapPost("/api/guided/card-interest", async (CardInterestRequest request, RecordCardInterest useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordCardInterest");
    }

    private static SalesTaxPaymentInput ToInput(SalesTaxPaymentRequest r) =>
        new(r.DatePaid, r.Period, r.PaidTo, r.Amount, r.LateFee, r.FeeAccountId, r.PaidFromAccountId, r.Entry);

    private static CardPayoutInput ToInput(CardPayoutRequest r) =>
        new(r.Date, r.BankAmount, r.GrossSales, r.ProcessorFee, r.SalesTax, r.SalesAccountId, r.BankAccountId, r.Entry);

    private static LoanPaymentInput ToInput(LoanPaymentRequest r) =>
        new(r.Date, r.PaymentAmount, r.InterestAmount, r.LoanAccountId, r.NewLoanName, r.BankAccountId, r.Entry, r.InterestAccountCode);

    private static CardPaymentInput ToInput(CardPaymentRequest r) =>
        new(r.Date, r.Amount, r.CardAccountId, r.BankAccountId, r.Entry);

    private static CardInterestInput ToInput(CardInterestRequest r) =>
        new(r.StatementDate, r.Amount, r.CardAccountId, r.Entry);
}
