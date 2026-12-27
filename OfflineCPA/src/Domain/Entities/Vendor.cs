using Domain.Enums;

namespace Domain.Entities;

/// <summary>
/// A contractor who may need a 1099. The full tax ID is never stored, only its kind and last four (TD-045);
/// the full number stays on the paper W-9.
/// </summary>
public class Vendor
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Issue1099 { get; set; }

    public VendorBusinessType BusinessType { get; set; }

    public VendorPaymentKind PaymentKind { get; set; }

    public bool IsAttorney { get; set; }

    public DateOnly? W9ReceivedOn { get; set; }

    public string? TaxIdKind { get; set; }

    public string? TaxIdLastFour { get; set; }
}
