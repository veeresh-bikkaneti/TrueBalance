using Domain.Enums;
using Domain.Ledger;

namespace Domain.Entities;

/// <summary>
/// One link between a posted ledger entry and the vendor it paid. Posted entries and
/// their postings are immutable, so the link lives in its own table: one entry pays at
/// most one vendor (unique on <see cref="LedgerEntryId"/>).
/// </summary>
public class VendorPayment
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid VendorId { get; private set; }
    public Guid LedgerEntryId { get; private set; }
    public PaidBy PaidBy { get; private set; }
    public DateTime LinkedAtUtc { get; private set; }

    private VendorPayment() { }

    /// <summary>Corrects how the linked payment was made (the 1099 summary counts on it).</summary>
    public void ChangePaidBy(PaidBy paidBy)
    {
        PaidBy = paidBy;
    }

    /// <summary>Creates a link. Invariants: a vendor id and a ledger entry id are required.</summary>
    /// <exception cref="LedgerRuleException">An id is empty.</exception>
    public static VendorPayment Create(Guid vendorId, Guid ledgerEntryId, PaidBy paidBy, DateTime linkedAtUtc)
    {
        if (vendorId == Guid.Empty)
            throw new LedgerRuleException("A vendor payment requires a vendor id.");
        if (ledgerEntryId == Guid.Empty)
            throw new LedgerRuleException("A vendor payment requires a ledger entry id.");
        return new VendorPayment
        {
            VendorId = vendorId,
            LedgerEntryId = ledgerEntryId,
            PaidBy = paidBy,
            LinkedAtUtc = linkedAtUtc
        };
    }
}
