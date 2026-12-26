namespace Domain.Enums;

/// <summary>A vendor's federal tax classification. <see cref="NotKnown"/> is never treated as exempt.</summary>
public enum VendorBusinessType
{
    NotKnown,
    Individual,
    Partnership,
    LlcPartnership,
    SingleOwnerLlc,
    LlcCorporation,
    CCorporation,
    SCorporation,
}

public enum VendorPaymentKind
{
    Services,
    Rent,
    LegalFees,
    GoodsOnly,
    Other,
}
