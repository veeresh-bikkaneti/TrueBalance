namespace Domain.Enums;

public enum AccountKind
{
    Bank,
    Receivable,
    Inventory,
    FixedAsset,
    AccumulatedDepreciation,
    CreditCard,
    Payable,
    PayrollLiability,
    Loan,
    OwnerDraws,
    OwnerContributions,
    NotSure,
    /// <summary>
    /// TD-087: Owner Equity 3000, the account the opening balances land in. Appended after NotSure
    /// on purpose: the kind is stored as its ordinal, so inserting a value would relabel stored rows.
    /// </summary>
    StartingBalances
}
