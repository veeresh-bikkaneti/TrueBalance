using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;

namespace Infrastructure.Papers.Kinds;

/// <summary>The receipt stub, listed as "Coming next" and disabled until the next slice fills it.</summary>
public sealed class ReceiptStubKind : IPaperKind
{
    public string Id => "receipt";
    public string DisplayName => "Receipt";
    public string DestinationLabel => "Goes to: Expenses (coming next)";
    public bool Enabled => false;

    public IReadOnlyList<PaperField> Fields { get; } = new[]
    {
        new PaperField("date", true, "The day it was paid.", PaperFieldType.Date),
        new PaperField("paidTo", true, "Who was paid.", PaperFieldType.Text),
        new PaperField("amount", true, "How much was paid.", PaperFieldType.Amount)
    };

    public KindSuggestion Score(PaperDocument document)
        => new(0, new[] { "Coming next." });

    public IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template)
        => Array.Empty<KindRecord>();

    public IReadOnlyList<PaperCheck> Check(PaperDocument document, PaperTemplate template,
        IReadOnlyList<KindRecord> records, IReadOnlyList<StagedRow> existingRows)
        => Array.Empty<PaperCheck>();
}
