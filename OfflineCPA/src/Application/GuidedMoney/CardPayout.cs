using System.Globalization;
using Application.Ledger;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>
/// What the Split a card payout screen sends. <c>BankAmount</c> is the net deposit on the bank line; the three parts are the
/// gross card sales, the processor's fee and the sales tax collected on those sales.
/// </summary>
public sealed record CardPayoutInput(DateOnly Date, decimal BankAmount, decimal GrossSales, decimal ProcessorFee,
    decimal SalesTax, Guid SalesAccountId, Guid BankAccountId, EntryChoice? Entry);

/// <summary>
/// BG-379: one net card processor deposit splits into gross sales (Cr income), sales tax (Cr 2260) and the processor fee
/// (Dr fee). The bank line is the net: Dr bank = gross + tax - fee. A zero fee or tax line is left out, since MoneyEvent
/// refuses zero amounts.
/// </summary>
public static class CardPayoutLines
{
    public const string Source = "card-payout";
    public const string TaxCode = "2260";
    public const string TaxName = "Sales Tax Payable";

    /// <summary>The processor fee account for the chart: 6300 for a sole proprietor, 6200 for an S corporation.</summary>
    public static (string Code, string Name) FeeAccountFor(string? chart) => chart switch
    {
        "sole-proprietor" => ("6300", "Commissions and Fees"),
        "s-corporation" => ("6200", "Other Deductions"),
        _ => throw new LedgerRuleException("Set up your books before you split a card payout."),
    };

    /// <summary>The pure line builder. Preview and Save both call it, so they cannot disagree.</summary>
    public static MoneyEvent Build(CardPayoutInput input, Guid sourceId, Guid salesAccountId, Guid? taxAccountId, Guid? feeAccountId)
    {
        var lines = new List<EventLine> { new(salesAccountId, -input.GrossSales, "Card sales") };
        if (input.SalesTax > 0m)
            lines.Add(new EventLine(taxAccountId ?? throw new LedgerRuleException("Sales tax needs the 2260 account."),
                -input.SalesTax, "Sales tax on card sales"));
        if (input.ProcessorFee > 0m)
            lines.Add(new EventLine(feeAccountId ?? throw new LedgerRuleException("Pick the account the processor fee posts to."),
                input.ProcessorFee, "Processor fee"));
        return new MoneyEvent(Source, sourceId, input.Date, input.BankAccountId, input.BankAmount, lines,
            "Card processor payout", input.Entry ?? new EntryChoice("new"), "deposit", salesAccountId);
    }

    public static void ValidateFields(CardPayoutInput input)
    {
        if (input.GrossSales <= 0m) throw new LedgerRuleException("Enter the card sales, like 1800.00.");
        if (input.BankAmount <= 0m) throw new LedgerRuleException("Enter the amount of the bank line, like 1842.15.");
        if (input.ProcessorFee < 0m) throw new LedgerRuleException("A processor fee can't be negative.");
        if (input.SalesTax < 0m) throw new LedgerRuleException("Sales tax can't be negative.");
        Money.Validated(input.GrossSales);
        Money.Validated(input.BankAmount);
        Money.Validated(input.ProcessorFee);
        Money.Validated(input.SalesTax);
        var parts = input.GrossSales + input.SalesTax - input.ProcessorFee;
        if (parts != input.BankAmount)
            throw new LedgerRuleException(
                $"The parts add up to {Usd(parts)}, but the bank line is {Usd(input.BankAmount)}. They are {Usd(Math.Abs(parts - input.BankAmount))} apart.");
    }

    internal static string Usd(decimal amount) => "$" + amount.ToString("N2", CultureInfo.InvariantCulture);
}
