using System.Globalization;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Payroll;

public sealed record PayrollTaxLineInput(Guid AccountId, decimal Amount);

/// <summary>What the Pay payroll taxes screen sends. Each line is one payroll liability account and the amount paid off it.</summary>
public sealed record PayrollTaxPaymentInput(DateOnly DatePaid, PayrollForm Form, int Year, int? Quarter, Guid PaidFromAccountId,
    IReadOnlyList<PayrollTaxLineInput> Lines, EntryChoice? Entry, string? Confirmation = null);

/// <summary><c>Limit</c> is the most this payment can pay for its form and period: what is still owed.</summary>
public sealed record PayrollTaxPreview(EntryPreview Entry, decimal Owed, decimal Limit);

public sealed record PayrollTaxSaved(Guid PaymentId, Guid EntryId);

internal sealed record PayrollTaxPlan(MoneyEvent Event, PayrollTaxPayment Payment, IReadOnlyDictionary<Guid, Account> Accounts,
    decimal Owed);

/// <summary>
/// The one plan Preview and Save both use. Only payroll liability accounts can be paid here (never sales tax), no line can
/// exceed the balance on its account, and the total cannot exceed what is owed for the form and period.
/// </summary>
public sealed class PreviewPayrollTaxPayment(ILedgerStore ledger, IClock clock, GetPayrollYear years, IPiiMasker masker)
{
    public async Task<PayrollTaxPreview> PreviewAsync(PayrollTaxPaymentInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        // Show the memo as the ledger will keep it: a confirmation number that looks like a card number is masked on save.
        var entry = EntryPreview.Of(plan.Event, plan.Accounts, new HashSet<Guid>());
        entry = entry with { Lines = entry.Lines.Select(l => l with { Memo = l.Memo is null ? null : masker.Mask(l.Memo) }).ToList() };
        return new PayrollTaxPreview(entry, plan.Owed, plan.Owed);
    }

    internal async Task<PayrollTaxPlan> PlanAsync(PayrollTaxPaymentInput input, CancellationToken ct)
    {
        if (input.DatePaid == default)
            throw new LedgerRuleException("Choose the date you paid.");
        if (input.Lines.Count == 0)
            throw new LedgerRuleException("Enter the amount paid on each payroll liability account.");

        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = accounts.FirstOrDefault(a => a.Id == input.PaidFromAccountId && a.IsActive
                && a.Kind is (AccountKind.Bank or AccountKind.CreditCard))
            ?? throw new LedgerRuleException("Pick the bank or card account it was paid from.");

        var summary = await years.GetAsync(input.Year, ct);
        var owed = summary.OwedFor(input.Form, input.Quarter);
        var balances = await ledger.GetAccountBalancesAsync(ct);
        var shown = new Dictionary<Guid, Account> { [bank.Id] = bank };
        var lines = new List<PayrollTaxPaymentLine>();
        foreach (var line in input.Lines)
        {
            var account = accounts.FirstOrDefault(a => a.Id == line.AccountId && a.IsActive
                    && a.Type == AccountType.Liability && a.Kind == AccountKind.PayrollLiability)
                ?? throw new LedgerRuleException(
                    "Pick a payroll liability account for each line. Sales tax and other liabilities are not paid here.");
            var creditOwed = Math.Max(0m, -(balances.FirstOrDefault(b => b.AccountId == account.Id)?.Balance ?? 0m));
            var entered = PayrollTaxPaymentLine.Create(account.Id, line.Amount).Amount;
            if (entered > creditOwed)
                throw new LedgerRuleException(
                    $"This is more than the {Usd(creditOwed)} owed on {account.Code} {account.Name}. Enter {Usd(creditOwed)} or less.");
            shown[account.Id] = account;
            lines.Add(PayrollTaxPaymentLine.Create(account.Id, entered));
        }

        var payment = PayrollTaxPayment.Create(Guid.NewGuid(), input.DatePaid, input.Form, input.Year, input.Quarter,
            bank.Id, lines, clock.UtcNow);
        if (payment.Total > owed)
            throw new LedgerRuleException(
                $"This is more than the {Usd(owed)} owed for {Label(input)}. Enter {Usd(owed)} or less.");

        // The confirmation number rides in the entry memo (no column to add). Refused by length only: the value is never echoed.
        var confirmation = input.Confirmation?.Trim();
        if (confirmation is { Length: > 40 })
            throw new LedgerRuleException("The confirmation number is longer than 40 characters. Check what the bank gave you.");
        var memo = string.IsNullOrEmpty(confirmation)
            ? $"{Label(input)} payment"
            : $"{Label(input)} payment, confirmation {confirmation}";
        var moneyLines = lines.Select(l => new EventLine(l.AccountId, l.Amount, memo)).ToList();
        var evt = new MoneyEvent(PayrollTaxPayment.LinkSource, payment.Id, input.DatePaid, bank.Id, -payment.Total, moneyLines,
            memo, input.Entry ?? new EntryChoice("new"), "payment", lines[0].AccountId);
        return new PayrollTaxPlan(evt, payment, shown, owed);
    }

    private static string Label(PayrollTaxPaymentInput input) => input.Form switch
    {
        PayrollForm.Form941 => $"Form 941 Q{input.Quarter} {input.Year}",
        PayrollForm.StateIncome => $"state income tax Q{input.Quarter} {input.Year}",
        _ => $"Form 940 {input.Year}"
    };

    internal static string Usd(decimal amount) => "$" + amount.ToString("N2", CultureInfo.InvariantCulture);
}

/// <summary>
/// Save: one transaction. The plan is checked again, the lock is checked, then the money posts through
/// <see cref="MoneyEventPosting"/> (so the bank line can be the one already imported) and the payment is stored with its entry.
/// </summary>
public sealed class RecordPayrollTaxPayment(ILedgerStore ledger, IBookLinkStore links, IPayrollTaxPaymentStore payments,
    PreviewPayrollTaxPayment preview, MoneyEventPosting posting)
{
    public Task<PayrollTaxSaved> HandleAsync(PayrollTaxPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.DatePaid, ct);
        var entryId = await posting.RecordAsync(plan.Event, ct);
        plan.Payment.MarkPosted(entryId);
        await payments.AddPaymentAsync(plan.Payment, ct);
        return new PayrollTaxSaved(plan.Payment.Id, entryId);
    }, ct);
}
