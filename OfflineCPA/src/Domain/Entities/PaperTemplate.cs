using Domain.Enums;

namespace Domain.Entities;

/// <summary>
/// A named layout for one kind of paper, saved on this PC only. The field map
/// and options are JSON: the field map sends each field name to a column index,
/// a fixed-width range, a header name (migrated profiles), or null when the
/// paper does not carry the field. The fingerprint is a SHA-256 over the format,
/// the column count and the normalized header labels, never over values.
/// </summary>
public class PaperTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The name the person typed. Masked before it is stored.</summary>
    public string Name { get; set; } = string.Empty;
    public string KindId { get; set; } = string.Empty;
    public PaperFormat Format { get; set; }
    /// <summary>Null for templates migrated from CSV profiles, which have no headers.</summary>
    public string? LayoutFingerprint { get; set; }
    public string FieldMapJson { get; set; } = "{}";
    public string OptionsJson { get; set; } = "{}";
    public int TimesUsed { get; set; }
    public DateTime? LastUsedUtc { get; set; }
    /// <summary>Set only by a person confirming the layout. A file alone can never set this.</summary>
    public bool LayoutConfirmed { get; set; }
}
