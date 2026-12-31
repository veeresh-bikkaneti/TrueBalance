using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.TaxPayments;

/// <summary>The posting facts for one payment: the accounts it moves money between, and the link to save, if any.</summary>
internal sealed record Resolved(Guid? DebitAccountId, Guid? BankAccountId, LinkRequest? Request);

/// <summary>Fixed rules for TD-038 tax payments. Pure checks; the use case reads the accounts.</summary>
internal static class TaxPaymentRules
{
    public const string Source = "tax-payment";
    public const string Household = "household";
    public const string SoleProprietor = "sole-proprietor";
    public const string SCorporation = "s-corporation";
    public const int MaxStateLength = 60;
    public const int MaxConfirmationLength = 100;

    // The chart's Taxes and Licenses account. A federal income tax may never land here.
    private const string TaxesAndLicensesCode = "5600";

    public static void ValidateFields(TaxPaymentInput input, string booksKind)
    {
        if (input.TaxYear is < 1900 or > 9999) throw new LedgerRuleException("Pick the tax year.");
        if (input.Amount <= 0m) throw new LedgerRuleException("Enter an amount, like 1500.00.");
        Money.Validated(input.Amount);
        if (!TaxPaymentChoices.IsType(input.Type)) throw new LedgerRuleException("Pick estimated, overpayment, or extension.");
        if (!WhoAllowed(booksKind, input.Who)) throw new LedgerRuleException(WhoHelp(booksKind));
        if (input.Who == TaxPaymentChoices.Shareholder && input.ShareholderId is null)
            throw new LedgerRuleException("Pick the shareholder this payment is for.");

        var state = (input.StateName ?? string.Empty).Trim();
        if (input.Federal && state.Length > 0)
            throw new LedgerRuleException("A payment is federal or state, not both. Enter it as two payments.");
        if (!input.Federal && state.Length == 0) throw new LedgerRuleException("Pick federal, or enter the state.");
        if (state.Length > MaxStateLength) throw new LedgerRuleException($"Keep the state name under {MaxStateLength} characters.");
        if ((input.Confirmation ?? string.Empty).Trim().Length > MaxConfirmationLength)
            throw new LedgerRuleException($"Keep the confirmation under {MaxConfirmationLength} characters.");
        if (input.Type != TaxPaymentChoices.Extension && input.Quarter is not (>= 1 and <= 4))
            throw new LedgerRuleException("Pick the quarter this payment is for.");
    }

    public static bool WhoAllowed(string booksKind, string who) => booksKind switch
    {
        SCorporation => who is TaxPaymentChoices.Shareholder or TaxPaymentChoices.Company,
        Household or SoleProprietor => who is TaxPaymentChoices.You or TaxPaymentChoices.Spouse,
        _ => false
    };

    /// <summary>Business money only. Household books never post, an overpayment never posts, a personal account never posts.</summary>
    public static bool Posts(string booksKind, string type, Guid? paidFromAccountId) =>
        booksKind != Household && type != TaxPaymentChoices.Overpayment && paidFromAccountId is not null;

    /// <summary>Household books set no bank kinds, so a household link only needs an active account.</summary>
    public static Account ActiveAccount(IReadOnlyList<Account> accounts, Guid id) =>
        accounts.FirstOrDefault(a => a.Id == id && a.IsActive)
        ?? throw new LedgerRuleException("Pick the account it was paid from, so the entry can be matched.");

    public static Account BankAccount(IReadOnlyList<Account> accounts, Guid id)
    {
        var account = accounts.FirstOrDefault(a => a.Id == id && a.IsActive)
            ?? throw new LedgerRuleException("Pick the business account it was paid from.");
        if (account.Kind is not (AccountKind.Bank or AccountKind.CreditCard))
            throw new LedgerRuleException("Pick a bank or card account for the money that paid this.");
        return account;
    }

    /// <summary>The owner's draw account. The server picks it from the kind, never from a client id.</summary>
    public static Account OwnerDrawsAccount(IReadOnlyList<Account> accounts) =>
        accounts.Where(a => a.IsActive && a.Kind == AccountKind.OwnerDraws)
            .OrderBy(a => a.Code, StringComparer.Ordinal).FirstOrDefault()
        ?? throw new LedgerRuleException("Your books have no owner draws account to post this to.");

    /// <summary>A company's own tax. Never a bank, card or income account; federal also never an expense or 5600.</summary>
    public static Account CompanyAccount(IReadOnlyList<Account> accounts, Guid? id, bool federal)
    {
        var account = id is { } accountId ? accounts.FirstOrDefault(a => a.Id == accountId && a.IsActive) : null;
        if (account is null) throw new LedgerRuleException("Pick the company account this tax is paid to.");
        if (account.Kind is AccountKind.Bank or AccountKind.CreditCard)
            throw new LedgerRuleException("A company tax can't go to a bank or card account. Pick the account your preparer names.");
        if (account.Type == AccountType.Revenue)
            throw new LedgerRuleException("A company tax can't go to an income account. Pick the account your preparer names.");
        if (federal && (account.Type == AccountType.Expense || account.Code == TaxesAndLicensesCode))
            throw new LedgerRuleException("Federal income tax is not a deductible expense. Pick an account your preparer names that is not an expense.");
        return account;
    }

    /// <summary>The debit side, for telling whether a save moved money to another account.</summary>
    public static Guid DebitKey(string who, Guid? companyAccountId) =>
        who == TaxPaymentChoices.Company ? companyAccountId ?? Guid.Empty : Guid.Empty;

    public static string TypeLabel(string type) => type switch
    {
        TaxPaymentChoices.Overpayment => "Overpayment applied",
        TaxPaymentChoices.Extension => "Extension payment",
        _ => "Estimated tax payment"
    };

    private static string WhoHelp(string booksKind) => booksKind == SCorporation
        ? "For an S corporation, pick a shareholder or the company."
        : "Pick you or your spouse.";
}
