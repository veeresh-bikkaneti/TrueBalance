namespace Domain.Enums;

/// <summary>How an expense was paid. Business-card and bank payments are usually already in a statement.</summary>
public enum PaidWith
{
    BusinessCard,
    Cash,
    PersonalCard,
    /// <summary>The paper or the person did not say how it was paid. A question, never assumed to be the business card.</summary>
    NotKnown,
    /// <summary>A debit card or bank transfer: the money left an asset account. Stored as a number, so keep it last.</summary>
    DebitOrBank
}

/// <summary>Household healthcare: was it paid back by insurance?</summary>
public enum InsuranceAnswer
{
    None,
    Yes,
    No,
    NotYet
}

/// <summary>Where an expense record stands.</summary>
public enum ExpenseStatus
{
    /// <summary>Needs a business purpose and a category picked by the person.</summary>
    NeedsDetails,
    /// <summary>The paper did not say how it was paid; the person picks on the Expenses screen.</summary>
    NeedsPaidWith,
    /// <summary>Matched a card line already in the books; posts nothing new.</summary>
    Matched,
    /// <summary>Ready: has purpose and category; can be posted.</summary>
    ReadyToPost,
    Posted,
    /// <summary>Was posted, then taken back with a reversing entry. Kept for the trail, shown nowhere. Stored as a number, so keep it last.</summary>
    Deleted
}

/// <summary>The person's own choice for a personal-card expense. TrueBalance picks neither for them.</summary>
public enum PersonalCardChoice
{
    /// <summary>"Pay me back later" — credits a liability account.</summary>
    PayMeBackLater,
    /// <summary>"Count it as money I put in" — credits an equity account.</summary>
    MoneyIPutIn
}
