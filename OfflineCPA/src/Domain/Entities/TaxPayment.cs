namespace Domain.Entities;

/// <summary>
/// Fixed words for a tax payment. The database and the wire use these exact strings.
/// </summary>
public static class TaxPaymentChoices
{
    public const string You = "you";
    public const string Spouse = "spouse";
    public const string Shareholder = "shareholder";
    public const string Company = "company";

    public const string Estimated = "estimated";
    public const string Overpayment = "overpayment";
    public const string Extension = "extension";

    public static bool IsWho(string value) => value is You or Spouse or Shareholder or Company;

    public static bool IsType(string value) => value is Estimated or Overpayment or Extension;
}

/// <summary>
/// One estimated tax payment, extension payment, or overpayment applied (TD-038). Money is decimal.
/// The ledger entry, if any, is tied through <c>BookLink</c> with source "tax-payment".
/// </summary>
public class TaxPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public int TaxYear { get; set; }

    /// <summary>you, spouse, shareholder, or company. See <see cref="TaxPaymentChoices"/>.</summary>
    public string Who { get; set; } = string.Empty;

    public Guid? ShareholderId { get; set; }

    public bool Federal { get; set; }

    public string? StateName { get; set; }

    /// <summary>estimated, overpayment, or extension. See <see cref="TaxPaymentChoices"/>.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>1 to 4, or null when the payment has no quarter (extensions).</summary>
    public int? Quarter { get; set; }

    public DateOnly DatePaid { get; set; }

    public decimal Amount { get; set; }

    public string? Confirmation { get; set; }

    /// <summary>The business bank or card it was paid from. Null means a personal account: nothing posts.</summary>
    public Guid? PaidFromAccountId { get; set; }

    /// <summary>The company's own account, used only for an S corporation's company payment.</summary>
    public Guid? CompanyAccountId { get; set; }

    public Guid? PaperId { get; set; }

    /// <summary>Bank lines the person confirmed as a different payment (comma separated Guids). Kept so a later edit is not blocked again.</summary>
    public string? DifferentFromLineIds { get; set; }

    public DateTime CreatedUtc { get; set; }
}
