using Application.Ledger;

namespace Application.TaxPayments;

/// <summary>
/// What the form sends (TD-038). <c>Entry</c> is needed only when something posts, or for a household link.
/// </summary>
public sealed record TaxPaymentInput(
    int TaxYear, string Who, Guid? ShareholderId, bool Federal, string? StateName, string Type, int? Quarter,
    DateOnly DatePaid, decimal Amount, string? Confirmation, Guid? PaidFromAccountId, Guid? CompanyAccountId,
    Guid? PaperId, EntryChoice? Entry, Guid[]? DifferentFromLineIds = null);

/// <summary>
/// One saved payment. <c>EntryMode</c> is "posted", "linked", or "recordOnly". <c>EntryReversed</c> is true when the
/// linked entry was reversed on the Ledger screen: the row is listed but not counted in the totals.
/// </summary>
public sealed record TaxPaymentRow(
    Guid Id, int TaxYear, DateOnly DatePaid, int? Quarter, string Who, Guid? ShareholderId, string? ShareholderName,
    bool Federal, string? StateName, string Type, decimal Amount, string? Confirmation, Guid? PaidFromAccountId,
    Guid? CompanyAccountId, Guid? PaperId, Guid? EntryId, string EntryMode, bool EntryReversed);

public sealed record QuarterTotal(int Quarter, decimal Federal, decimal State);

public sealed record ShareholderRow(Guid Id, string Name);

public sealed record TaxPaymentOverview(
    int TaxYear, string BooksKind, decimal FederalTotal, decimal StateTotal, IReadOnlyList<QuarterTotal> Quarters,
    IReadOnlyList<TaxPaymentRow> Payments, IReadOnlyList<ShareholderRow> Shareholders);
