using System.Text.RegularExpressions;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Pii;

namespace Application.Vendors;

public sealed record VendorTaxDetails(
    VendorBusinessType BusinessType, VendorPaymentKind PaymentKind, bool IsAttorney, DateOnly? W9ReceivedOn);

/// <param name="Warning">Set after a save when another vendor looks like the same person.</param>
public sealed record VendorRow(
    Guid Id, string Name, bool Issue1099, string? TaxIdType, string? TaxIdLastFour, VendorTaxDetails Tax, string? Warning = null);

public sealed class VendorInputException(string message, string? field = null) : Exception(message)
{
    /// The form field the message is about (for example "taxId"), so the screen can link the error to its input.
    public string? Field { get; } = field;
}

public sealed class VendorNotFoundException() : Exception("That vendor is not on the list.");

public interface IVendorStore
{
    Task<IReadOnlyList<Vendor>> ListAsync(CancellationToken cancellationToken = default);

    Task<Vendor?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Vendor vendor, CancellationToken cancellationToken = default);

    Task SaveAsync(CancellationToken cancellationToken = default);
}

public sealed class VendorUseCases(IVendorStore store, IPiiMasker masker, IBookSettingsStore? settings = null)
{
    public const int MaxStoredNameLength = 400;

    public async Task<IReadOnlyList<VendorRow>> ListAsync(CancellationToken cancellationToken = default)
    {
        var vendors = await store.ListAsync(cancellationToken);
        var business = await BusinessNameAsync(cancellationToken);
        return vendors.Select(vendor => ToRow(vendor, business)).ToArray();
    }

    public async Task<VendorRow> AddAsync(
        string? name, bool issue1099, string? taxIdType, string? taxId, CancellationToken cancellationToken = default,
        VendorTaxDetails? tax = null, string? taxIdLastFour = null)
    {
        var business = await BusinessNameAsync(cancellationToken);
        var maskedName = MaskName(name, business);
        var parts = string.IsNullOrWhiteSpace(taxId) ? null : TaxIdShape.Read(masker, taxIdType, taxId);
        // A W-9 typed by hand gives only the last four digits (TD-181 follow-up).
        parts ??= string.IsNullOrWhiteSpace(taxIdLastFour) ? null : TaxIdShape.ReadLastFour(taxIdType, taxIdLastFour);
        var vendor = new Vendor
        {
            Id = Guid.NewGuid(),
            Name = maskedName,
            Issue1099 = issue1099,
            TaxIdKind = parts?.Kind,
            TaxIdLastFour = parts?.Last4,
        };
        Apply(vendor, tax);
        await store.AddAsync(vendor, cancellationToken);
        await store.SaveAsync(cancellationToken);
        return await SavedRowAsync(vendor, business, cancellationToken);
    }

    public async Task<VendorRow> EditAsync(Guid id, string? name, bool issue1099, CancellationToken cancellationToken = default,
        VendorTaxDetails? tax = null)
    {
        var vendor = await store.FindAsync(id, cancellationToken) ?? throw new VendorNotFoundException();
        var business = await BusinessNameAsync(cancellationToken);
        vendor.Name = MaskName(name, business);
        vendor.Issue1099 = issue1099;
        Apply(vendor, tax);
        await store.SaveAsync(cancellationToken);
        return await SavedRowAsync(vendor, business, cancellationToken);
    }

    public async Task<VendorRow> ReplaceTaxIdAsync(
        Guid id, string? taxIdType, string? taxId, CancellationToken cancellationToken = default, string? taxIdLastFour = null)
    {
        var vendor = await store.FindAsync(id, cancellationToken) ?? throw new VendorNotFoundException();
        if (string.IsNullOrWhiteSpace(taxId) && string.IsNullOrWhiteSpace(taxIdLastFour))
        {
            throw new VendorInputException("Enter a tax ID.", "taxId");
        }

        var parts = string.IsNullOrWhiteSpace(taxId)
            ? TaxIdShape.ReadLastFour(taxIdType, taxIdLastFour!)
            : TaxIdShape.Read(masker, taxIdType, taxId);
        vendor.TaxIdKind = parts.Kind;
        vendor.TaxIdLastFour = parts.Last4;
        await store.SaveAsync(cancellationToken);
        return await SavedRowAsync(vendor, await BusinessNameAsync(cancellationToken), cancellationToken);
    }

    /// <summary>Without the full ID, the same name and last four is the only sign of a vendor saved twice.</summary>
    private async Task<VendorRow> SavedRowAsync(Vendor vendor, string? business, CancellationToken cancellationToken)
    {
        var twin = vendor.TaxIdLastFour is not null && (await store.ListAsync(cancellationToken)).Any(other =>
            other.Id != vendor.Id && other.TaxIdLastFour == vendor.TaxIdLastFour
            && other.Name.Equals(vendor.Name, StringComparison.OrdinalIgnoreCase));
        var row = ToRow(vendor, business);
        return twin ? row with { Warning = "Another vendor has the same name and last four digits. Check you have not added them twice." } : row;
    }

    /// <summary>No details sent means keep what is saved.</summary>
    private static void Apply(Vendor vendor, VendorTaxDetails? tax)
    {
        if (tax is null)
        {
            return;
        }

        vendor.BusinessType = tax.BusinessType;
        vendor.PaymentKind = tax.PaymentKind;
        vendor.IsAttorney = tax.IsAttorney;
        vendor.W9ReceivedOn = tax.W9ReceivedOn;
    }

    private async Task<string?> BusinessNameAsync(CancellationToken cancellationToken)
    {
        if (settings is null)
        {
            return null;
        }

        return (await settings.GetAsync(cancellationToken))?.BusinessName;
    }

    private string MaskName(string? name, string? business)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new VendorInputException("Enter a name.");
        }

        if (trimmed.Length > 200)
        {
            throw new VendorInputException("That name is too long.");
        }

        var masked = VendorNamePrivacy.Show(masker, trimmed, business);
        if (string.IsNullOrWhiteSpace(masked) || masked.Length > MaxStoredNameLength)
        {
            throw new VendorInputException("That name is too long.");
        }

        return masked;
    }

    private VendorRow ToRow(Vendor vendor, string? business) =>
        new(vendor.Id, VendorNamePrivacy.Show(masker, vendor.Name, business), vendor.Issue1099, vendor.TaxIdKind, vendor.TaxIdLastFour,
            new VendorTaxDetails(vendor.BusinessType, vendor.PaymentKind, vendor.IsAttorney, vendor.W9ReceivedOn));
}

/// <summary>
/// A vendor name is a name field. A person is stored and shown as [NAME fp:...].
/// The business name stays readable. A value that is already a token is left as it is.
/// </summary>
public static class VendorNamePrivacy
{
    private static readonly Regex CompanyEnding = new(
        @"\S[\s,]+(inc|incorporated|corp|corporation|llc|l\.l\.c|llp|ltd|limited|company)\.?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // The word must end the name, or sit just before a store number. "Store manager Pat Example" is a person.
    // Words that are also surnames (Baker, Cook, Banks) stay off this list.
    private static readonly Regex BusinessEnding = new(
        @"(?:^|[\s,&])(co|shops?|stores?|supply|supplies|services?|markets?|bakery|cafe|restaurant|pharmacy|hardware"
        + @"|insurance|rentals?|solutions|associates|studios?|depot|center|centre)\.?(?:\s+#?\s*\d{1,6})?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A legal ending such as LLC, or a closing business word such as shop, marks a business, not a person.</summary>
    public static bool IsCompany(string name)
        => CompanyEnding.IsMatch(name.Trim()) || BusinessEnding.IsMatch(name.Trim());

    public static string Show(IPiiMasker masker, string? name, string? business)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Contains(" fp:", StringComparison.Ordinal))
        {
            return trimmed;
        }

        if (!string.IsNullOrWhiteSpace(business)
            && trimmed.Equals(business.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        // A legal company ending marks a business, not a person. It is still scanned for
        // other private values, just not read as a name field.
        if (IsCompany(trimmed))
        {
            return masker.Mask(trimmed);
        }

        var marked = masker.Mask("Name: " + trimmed);
        const string prefix = "Name: ";
        return marked.StartsWith(prefix, StringComparison.Ordinal) ? marked[prefix.Length..] : marked;
    }
}

internal sealed record TaxIdParts(string Kind, string Last4);

internal static class TaxIdShape
{
    public const string Ssn = "ssn";
    public const string Ein = "ein";

    public static TaxIdParts Read(IPiiMasker masker, string? kind, string raw)
    {
        var normalized = (kind ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized is not (Ssn or Ein))
        {
            throw new VendorInputException("Choose SSN or EIN for the tax ID.", "taxId");
        }

        if (raw.Any(char.IsLetter))
        {
            throw new VendorInputException("A tax ID is digits and separators only.", "taxId");
        }

        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length != 9)
        {
            throw new VendorInputException("A tax ID needs 9 digits.", "taxId");
        }

        var probe = normalized == Ssn ? digits : digits[..2] + "-" + digits[2..];
        var detailed = masker.MaskDetailed(probe);
        var type = normalized == Ssn ? PiiType.Ssn : PiiType.EinItin;
        var match = detailed.Matches.FirstOrDefault(item => item.Type == type && item.Last4 == digits[^4..]);
        if (match is null || detailed.MaskedText.Contains(digits, StringComparison.Ordinal))
        {
            throw new VendorInputException(normalized == Ssn ? "That is not a valid SSN." : "That is not a valid EIN.");
        }

        return new TaxIdParts(normalized, match.Last4);
    }

    /// <summary>The last four digits only, typed by hand. A full SSN or EIN is refused, so it is never kept.</summary>
    public static TaxIdParts ReadLastFour(string? kind, string raw)
    {
        var normalized = (kind ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized is not (Ssn or Ein))
        {
            throw new VendorInputException("Choose SSN or EIN for the tax ID.", "taxId");
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 4 && trimmed.All(c => c is >= '0' and <= '9'))
        {
            return new TaxIdParts(normalized, trimmed);
        }

        if (trimmed.Count(char.IsDigit) > 4)
        {
            throw new VendorInputException("Type only the last four digits, not the full SSN or EIN.", "taxId");
        }

        throw new VendorInputException("Type exactly four digits for the last four of the tax ID.", "taxId");
    }
}
