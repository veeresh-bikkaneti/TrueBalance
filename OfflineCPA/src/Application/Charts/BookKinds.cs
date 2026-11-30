namespace Application.Charts;

/// <summary>A kind of books, with the plain-words copy the setup screen shows for it.</summary>
public sealed record BookKindInfo(string Kind, string Label, string Description, string? TaxFormLabel);

public static class BookKinds
{
    public static readonly IReadOnlyList<BookKindInfo> All =
    [
        new("household", "Household", "Budget and spending. No tax-form map.", null),
        new("sole-proprietor", "Sole proprietor or single-member LLC", "Maps to Schedule C.", "Schedule C"),
        new("s-corporation", "S corporation", "Maps to Form 1120-S.", "Form 1120-S"),
    ];

    public static BookKindInfo? Find(string kind) =>
        All.FirstOrDefault(info => string.Equals(info.Kind, kind, StringComparison.OrdinalIgnoreCase));
}
