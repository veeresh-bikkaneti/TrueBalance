using Application.Ledger;
using Domain.Entities;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>What the Pay sales tax screen sends. <c>Amount</c> is the tax part only; the late fee or interest is separate.</summary>
public sealed record SalesTaxPaymentInput(DateOnly DatePaid, string Period, string? PaidTo, decimal Amount, decimal LateFee,
    Guid? FeeAccountId, Guid PaidFromAccountId, EntryChoice? Entry);

/// <summary>
/// BG-377: paying collected sales tax to the state. Dr 2260 Sales Tax Payable (the tax part), Dr the chosen expense account
/// (a late fee or interest, only if entered), Cr the bank or card account for the total. The tax part is never an expense.
/// </summary>
public static class SalesTaxPaymentLines
{
    public const string Source = "sales-tax-payment";
    public const string Code = "2260";
    public const string Name = "Sales Tax Payable";

    /// <summary>The pure line builder. Preview and Save both call it, so they cannot disagree.</summary>
    public static MoneyEvent Build(SalesTaxPaymentInput input, Guid sourceId, Guid taxAccountId, Guid bankAccountId, Guid? feeAccountId)
    {
        var memo = $"{input.Period} return";
        var lines = new List<EventLine> { new(taxAccountId, input.Amount, memo) };
        if (input.LateFee > 0m)
            lines.Add(new EventLine(feeAccountId ?? throw new LedgerRuleException("Pick the account the late fee posts to."),
                input.LateFee, $"Late fee or interest, {input.Period}"));
        var bankMemo = string.IsNullOrWhiteSpace(input.PaidTo) ? memo : $"{memo}, paid to {input.PaidTo.Trim()}";
        return new MoneyEvent(Source, sourceId, input.DatePaid, bankAccountId, -(input.Amount + input.LateFee), lines,
            bankMemo, input.Entry ?? new EntryChoice("new"), "payment", taxAccountId);
    }

    public static void ValidateFields(SalesTaxPaymentInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Period)) throw new LedgerRuleException("Say which period this return covers.");
        if (input.Amount <= 0m) throw new LedgerRuleException("Enter the amount, like 1236.40.");
        if (input.LateFee < 0m) throw new LedgerRuleException("A late fee can't be negative.");
        Money.Validated(input.Amount);
        Money.Validated(input.LateFee);
        if (input.LateFee > 0m && input.FeeAccountId is null)
            throw new LedgerRuleException("Pick the account the late fee posts to.");
        if (input.PaidTo is { Length: > 60 }) throw new LedgerRuleException("Keep the name under 60 characters.");
    }
}
