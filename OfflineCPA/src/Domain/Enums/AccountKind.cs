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
    StartingBalances,
    /// <summary>TD-041: sales tax charged to the buyer and owed to the state. Not a bill, so not Payable.</summary>
    SalesTaxPayable,
    /// <summary>TD-108: an expense the owner marked as meals. Sets <c>Account.IsMeals</c>.</summary>
    Meals
}
