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
    string? NewLoanName, Guid BankAccountId, EntryChoice? Entry, string? InterestAccountCode = null,
    decimal? StartingBalance = null, string? Borrowing = null, EntryChoice? BorrowEntry = null, Guid? BorrowAssetId = null,
    DateOnly? BorrowedOn = null, decimal? BorrowedAmount = null);

/// <summary>What the Pay a card screen sends. The whole amount is the payment; it is never split.</summary>
public sealed record CardPaymentRequest(DateOnly Date, decimal Amount, Guid CardAccountId, Guid BankAccountId, EntryChoice? Entry);

/// <summary>What the Record card interest screen sends. <c>StatementDate</c> is the statement's date for the charge.</summary>
public sealed record CardInterestRequest(DateOnly StatementDate, decimal Amount, Guid CardAccountId, EntryChoice? Entry);

/// <summary>What the Bounced payment screen sends. <c>OriginalEntryId</c> is the posted deposit that bounced (required); <c>SalesAccountId</c>
/// is set when the payment was booked as income; null means it paid an invoice.</summary>
public sealed record BouncedPaymentRequest(DateOnly Date, string Customer, decimal Amount, decimal BankFee, Guid? SalesAccountId,
    Guid? FeeAccountId, Guid BankAccountId, EntryChoice? Entry, Guid? OriginalEntryId);

/// <summary>What the Mark as earned screen sends. <c>DepositEntryId</c> is the held deposit from the overview.</summary>
public sealed record DepositEarnedRequest(DateOnly Date, Guid DepositEntryId, Guid SalesAccountId);

/// <summary>What the Won, money returned screen sends. <c>ChargebackEntryId</c> is the open chargeback from the overview.</summary>
public sealed record ChargebackWonRequest(DateOnly Date, Guid ChargebackEntryId, Guid BankAccountId, EntryChoice? Entry);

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
        services.TryAddScoped<GetCustomerMoney>();
        services.TryAddScoped<PreviewBouncedPayment>();
        services.TryAddScoped<RecordBouncedPayment>();
        services.TryAddScoped<PreviewRefund>();
        services.TryAddScoped<RecordRefund>();
        services.TryAddScoped<PreviewChargeback>();
        services.TryAddScoped<RecordChargeback>();
        services.TryAddScoped<PreviewChargebackWon>();
        services.TryAddScoped<RecordChargebackWon>();
        services.TryAddScoped<PreviewCustomerDeposit>();
        services.TryAddScoped<RecordCustomerDeposit>();
        services.TryAddScoped<PreviewDepositEarned>();
        services.TryAddScoped<RecordDepositEarned>();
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

        app.MapGet("/api/guided/loan-payments/booked-assets", async (Guid accountId, decimal amount, DateOnly date,
                GetLoanPayment useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.BookedAssetsAsync(accountId, amount, date, ct)))
            .WithName("GetLoanBookedAssets");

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

        app.MapGet("/api/guided/customer-money", async (GetCustomerMoney useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.GetAsync(ct)))
            .WithName("GetCustomerMoney");

        app.MapPost("/api/guided/customer-money/bounced-payment/preview", async (BouncedPaymentRequest request,
                PreviewBouncedPayment useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewBouncedPayment");

        app.MapPost("/api/guided/customer-money/bounced-payment", async (BouncedPaymentRequest request,
                RecordBouncedPayment useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordBouncedPayment");

        app.MapPost("/api/guided/customer-money/refund/preview", async (RefundRequest request, PreviewRefund useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewRefund");

        app.MapPost("/api/guided/customer-money/refund", async (RefundRequest request, RecordRefund useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordRefund");

        app.MapPost("/api/guided/customer-money/chargeback/preview", async (ChargebackRequest request, PreviewChargeback useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewChargeback");

        app.MapPost("/api/guided/customer-money/chargeback", async (ChargebackRequest request, RecordChargeback useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordChargeback");

        app.MapPost("/api/guided/customer-money/chargeback-won/preview", async (ChargebackWonRequest request,
                PreviewChargebackWon useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewChargebackWon");

        app.MapPost("/api/guided/customer-money/chargeback-won", async (ChargebackWonRequest request, RecordChargebackWon useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordChargebackWon");

        app.MapPost("/api/guided/customer-money/deposit/preview", async (DepositRequest request, PreviewCustomerDeposit useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewCustomerDeposit");

        app.MapPost("/api/guided/customer-money/deposit", async (DepositRequest request, RecordCustomerDeposit useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordCustomerDeposit");

        app.MapPost("/api/guided/customer-money/deposit-earned/preview", async (DepositEarnedRequest request,
                PreviewDepositEarned useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.PreviewAsync(ToInput(request), ct)))
            .WithName("PreviewDepositEarned");

        app.MapPost("/api/guided/customer-money/deposit-earned", async (DepositEarnedRequest request, RecordDepositEarned useCase,
                IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () => new { entryId = await useCase.HandleAsync(ToInput(request), ct) }))
            .WithName("RecordDepositEarned");
    }

    private static SalesTaxPaymentInput ToInput(SalesTaxPaymentRequest r) =>
        new(r.DatePaid, r.Period, r.PaidTo, r.Amount, r.LateFee, r.FeeAccountId, r.PaidFromAccountId, r.Entry);

    private static CardPayoutInput ToInput(CardPayoutRequest r) =>
        new(r.Date, r.BankAmount, r.GrossSales, r.ProcessorFee, r.SalesTax, r.SalesAccountId, r.BankAccountId, r.Entry);

    private static LoanPaymentInput ToInput(LoanPaymentRequest r) =>
        new(r.Date, r.PaymentAmount, r.InterestAmount, r.LoanAccountId, r.NewLoanName, r.BankAccountId, r.Entry, r.InterestAccountCode,
            r.StartingBalance, r.Borrowing, r.BorrowEntry, r.BorrowAssetId, r.BorrowedOn, r.BorrowedAmount);

    private static CardPaymentInput ToInput(CardPaymentRequest r) =>
        new(r.Date, r.Amount, r.CardAccountId, r.BankAccountId, r.Entry);

    private static CardInterestInput ToInput(CardInterestRequest r) =>
        new(r.StatementDate, r.Amount, r.CardAccountId, r.Entry);

    private static BouncedPaymentInput ToInput(BouncedPaymentRequest r) =>
        new(r.Date, r.Customer, r.Amount, r.BankFee, r.SalesAccountId, r.FeeAccountId, r.BankAccountId, r.Entry, r.OriginalEntryId);

    private static RefundInput ToInput(RefundRequest r) =>
        new(r.Date, r.Customer, r.Amount, r.SalesTax, r.BankAccountId, r.Entry);

    private static ChargebackInput ToInput(ChargebackRequest r) =>
        new(r.Date, r.Description, r.Amount, r.Fee, r.FeeAccountId, r.BankAccountId, r.Entry);

    private static ChargebackWonInput ToInput(ChargebackWonRequest r) =>
        new(r.Date, r.ChargebackEntryId, r.BankAccountId, r.Entry);

    private static DepositEarnedInput ToInput(DepositEarnedRequest r) =>
        new(r.Date, r.DepositEntryId, r.SalesAccountId);

    private static DepositInput ToInput(DepositRequest r) =>
        new(r.Date, r.Customer, r.Amount, r.BankAccountId, r.Entry);
}

/// <summary>What the Customer deposit screen sends. The deposit is held in 2500 Customer Deposits until the work is done.</summary>
public sealed record DepositRequest(DateOnly Date, string Customer, decimal Amount, Guid BankAccountId, EntryChoice? Entry);

/// <summary>What the Chargeback screen sends. <c>Description</c> is optional; the memo defaults to "Card chargeback".</summary>
public sealed record ChargebackRequest(DateOnly Date, string? Description, decimal Amount, decimal Fee, Guid? FeeAccountId,
    Guid BankAccountId, EntryChoice? Entry);

/// <summary>What the Refund screen sends. <c>Amount</c> is the whole refund; <c>SalesTax</c> is the part of it that was tax.</summary>
public sealed record RefundRequest(DateOnly Date, string Customer, decimal Amount, decimal SalesTax, Guid BankAccountId, EntryChoice? Entry);
