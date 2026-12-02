using System.Text.Json.Serialization;
using Domain.Pii;

namespace Application.Privacy;

/// <summary>How many values of one kind were found and replaced.</summary>
public sealed record KindTally(int Found, int Masked)
{
    public static KindTally None { get; } = new(0, 0);

    /// <summary>Every found value is replaced, so the two counts match.</summary>
    public static KindTally Of(int count) => new(count, count);

    public KindTally Add(KindTally other) => new(Found + other.Found, Masked + other.Masked);
}

/// <summary>The five kinds the privacy screen lists. A date of birth is masked and not listed here.</summary>
public sealed record PrivacyCounts(
    KindTally TaxIds,
    KindTally AccountNumbers,
    KindTally Addresses,
    KindTally PhoneNumbers,
    KindTally Emails)
{
    public static PrivacyCounts None { get; } = new(
        KindTally.None, KindTally.None, KindTally.None, KindTally.None, KindTally.None);

    public PrivacyCounts Add(PrivacyCounts other) => new(
        TaxIds.Add(other.TaxIds),
        AccountNumbers.Add(other.AccountNumbers),
        Addresses.Add(other.Addresses),
        PhoneNumbers.Add(other.PhoneNumbers),
        Emails.Add(other.Emails));
}

/// <summary>
/// One found item. Built from the kind, the last four digits when that kind keeps them, and the token.
/// Never a raw value and never a file name.
/// </summary>
public sealed record PrivacyPreviewItem(string Kind, string Last4, string Token, string Line);

public sealed record PrivacyFileSummary(
    Guid UploadId,
    PrivacyCounts Counts,
    IReadOnlyList<PrivacyPreviewItem> Preview,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note = null)
{
    public static PrivacyFileSummary Problem(Guid uploadId, string note) =>
        new(uploadId, PrivacyCounts.None, Array.Empty<PrivacyPreviewItem>(), note);
}

public sealed record PrivacyTotal(int Files, PrivacyCounts Counts);

public sealed record PrivacyCheckSummary(IReadOnlyList<PrivacyFileSummary> Files, PrivacyTotal Total);

/// <summary>Turns stored bytes into text. PDF goes through the PDF parser; CSV, OFX and QFX are text.</summary>
public interface IUploadText
{
    /// <summary>Null when this extension has no reader (an image, for example).</summary>
    Task<string?> ReadAsync(Stream content, string extension, CancellationToken cancellationToken);
}

/// <summary>Groups masker kinds into the five rows on the privacy screen.</summary>
public static class PrivacyKinds
{
    public static string? Bucket(PiiType type) => type switch
    {
        PiiType.Ssn or PiiType.EinItin => "tax",
        PiiType.BankAccountNumber or PiiType.AbaRoutingNumber or PiiType.Card => "account",
        PiiType.StreetAddress => "address",
        PiiType.Phone => "phone",
        PiiType.Email => "email",
        _ => null,
    };

    public static string Label(string bucket) => bucket switch
    {
        "tax" => "Tax ID",
        "account" => "Account number",
        "address" => "Address",
        "phone" => "Phone number",
        "email" => "Email address",
        _ => "Detail",
    };
}
