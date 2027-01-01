using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;

namespace Infrastructure.Papers.Kinds.Tax;

/// <summary>
/// A tax form kept as a masked text copy only (TD-181, TD-182). The form is recognised by its official
/// title and nothing else. It posts nothing: Add marks the paper added, and the masked copy is all that is kept.
/// </summary>
public abstract class MaskedTaxFormKind(string id, string displayName, string officialTitle) : IPaperKind
{
    public string Id => id;
    public string DisplayName => displayName;
    public string DestinationLabel => "Kept as a masked copy. Posts nothing.";
    public bool Enabled => true;
    public bool KeepsMaskedCopyOnly => true;
    protected string OfficialTitle => officialTitle;

    public virtual PaperDocument KeptCopy(PaperDocument raw, PaperDocument masked) => masked;
    public virtual IReadOnlyList<PaperField> Fields { get; } = Array.Empty<PaperField>();

    public string AddLabel(int count) => "Keep the masked copy";

    public bool IsForm(PaperDocument document) =>
        document.Lines.Any(l => l.Text.Contains(officialTitle, StringComparison.OrdinalIgnoreCase));

    public KindSuggestion Score(PaperDocument document) => IsForm(document)
        ? new KindSuggestion(100, new[] { $"The official title \"{officialTitle}\" is on the paper." })
        : new KindSuggestion(0, Array.Empty<string>());

    public IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template) =>
        new[] { new KindRecord(Fields.ToDictionary(f => f.Name, f => FieldValue(document, f))) };

    /// <summary>The masked value for one field. Empty when the form has no such line.</summary>
    protected virtual string FieldValue(PaperDocument document, PaperField field) => string.Empty;

    /// <summary>The text after "Label:" on the first line that starts with that label, or null.</summary>
    protected static string? After(PaperDocument document, string label)
    {
        foreach (var line in document.Lines)
        {
            var text = line.Text.Trim();
            var colon = text.IndexOf(':');
            if (colon > 0 && text[..colon].Trim().Equals(label, StringComparison.OrdinalIgnoreCase))
                return text[(colon + 1)..].Trim();
        }
        return null;
    }

    public IReadOnlyList<PaperCheck> Check(PaperDocument document, PaperTemplate template,
        IReadOnlyList<KindRecord> records, IReadOnlyList<StagedRow> existingRows,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null,
        AccountType? account = null) =>
        new[]
        {
            new PaperCheck("Kept as a masked copy", PaperCheckStatus.Passed,
                "Only the masked text is kept. Nothing is posted to the books.")
        };
}

/// <summary>The W-2 (Wage and Tax Statement). Kept as a masked copy; nothing is posted.</summary>
public sealed class W2Kind() : MaskedTaxFormKind("w2", "W-2", "Wage and Tax Statement")
{
}

/// <summary>
/// The W-9 (Request for Taxpayer Identification Number) a vendor sends. Shows the vendor name, the
/// tax-ID last four and the date for the person to confirm; nothing is posted.
/// </summary>
public sealed class W9Kind() : MaskedTaxFormKind("w9", "W-9", "Request for Taxpayer Identification Number")
{
    public override IReadOnlyList<PaperField> Fields { get; } = new[]
    {
        new PaperField("vendor", true, "The name on the form.", PaperFieldType.Text),
        new PaperField("taxIdLastFour", true, "The last four digits of the tax ID.", PaperFieldType.Text),
        new PaperField("date", true, "The date on the form.", PaperFieldType.Date)
    };

    protected override string FieldValue(PaperDocument document, PaperField field) => field.Name switch
    {
        "vendor" => After(document, "Name") ?? string.Empty,
        "taxIdLastFour" => LastFour(After(document, "Tax ID")),
        "date" => After(document, "Date") ?? string.Empty,
        _ => string.Empty
    };

    /// <summary>
    /// Keeps the official title, the name line, the last four digits of the tax ID and the date. The title stays
    /// so the saved copy still reads as this form (SetPaperKind checks the stored copy). The name is read from the
    /// raw text only when it has no digit at all; otherwise the masked name is kept, so no digit of a tax ID
    /// rides along in it. The full number, the address and every other line are never copied.
    /// </summary>
    public override PaperDocument KeptCopy(PaperDocument raw, PaperDocument masked)
    {
        var rawName = After(raw, "Name");
        var name = rawName is null ? null : rawName.Any(char.IsDigit) ? After(masked, "Name") : rawName;
        var taxId = new[] { "Tax ID", "SSN", "EIN" }.Select(label => After(raw, label)).FirstOrDefault(v => v is not null);
        var lastFour = taxId is null ? null : new string(taxId.Where(char.IsDigit).TakeLast(4).ToArray());
        var kept = new List<string> { OfficialTitle };
        if (name is not null) kept.Add($"Name: {name}");
        if (lastFour is not null) kept.Add($"Tax ID: ******{lastFour}");
        if (After(masked, "Date") is { } date) kept.Add($"Date: {date}");
        return masked with
        {
            Lines = kept.Select((text, i) => new PaperLine(text, 1, i + 1)).ToList(),
            Tables = new List<PaperTable>()
        };
    }

    /// <summary>The last four digits of the masked tax ID, the only part the masked copy keeps.</summary>
    private static string LastFour(string? taxId) =>
        taxId is null ? string.Empty : new string(taxId.Where(char.IsDigit).TakeLast(4).ToArray());
}
