using Domain.Enums;

namespace Domain.Entities;

public enum PaperStageState
{
    NotReached,
    Done,
    /// <summary>Stopped for the person, shown amber.</summary>
    NeedsYou,
    Failed
}

/// <summary>
/// One dropped paper in the inbox. The id is the vault document id. The masked
/// model is JSON; raw file bytes stay sealed in the vault and never reach this row.
/// </summary>
public class PaperRecord
{
    public Guid Id { get; set; }
    /// <summary>Sanitized and masked original file name.</summary>
    public string FileName { get; set; } = string.Empty;
    public PaperFormat Format { get; set; }
    public PaperStageState ReadStage { get; set; } = PaperStageState.NotReached;
    public PaperStageState MaskStage { get; set; } = PaperStageState.NotReached;
    public PaperStageState IdentifyStage { get; set; } = PaperStageState.NotReached;
    public PaperStageState LayoutStage { get; set; } = PaperStageState.NotReached;
    public PaperStageState ReadyStage { get; set; } = PaperStageState.NotReached;
    public string? SuggestedKindId { get; set; }
    public int SuggestedScore { get; set; }
    public string SuggestedEvidenceJson { get; set; } = "[]";
    public string? KindId { get; set; }
    public Guid? TemplateId { get; set; }
    /// <summary>All, Needs you, Ready, Can't read, Duplicate.</summary>
    public string Status { get; set; } = "Needs you";
    /// <summary>
    /// BG-182: set once at ingest when this paper's content hashes the same as an earlier
    /// inbox paper. Kept apart from Status so no later step (saving a layout, confirming a
    /// kind) can wipe the flag and let a second batch be built from the same content.
    /// </summary>
    public bool IsDuplicate { get; set; }
    /// <summary>
    /// BG-179: the person said this paper is left out on purpose. Stored per paper, so
    /// InboxRule.IsUnimported counts it as handled on the server too (Home readiness, the year
    /// close and the reports readiness all read one rule). Existing books migrate as not left out.
    /// </summary>
    public bool LeftOutOnPurpose { get; set; }
    /// <summary>
    /// BG-228: the short reason the person gave when leaving the paper out. Required when
    /// LeftOutOnPurpose is set; null when the paper is back in the inbox. Masked on the way out.
    /// </summary>
    public string? LeftOutReason { get; set; }
    /// <summary>A fixed sentence, or one naming a page or row only. Never a value from the file.</summary>
    public string? ErrorMessage { get; set; }
    public string? MaskedModelJson { get; set; }
    public DateTime CreatedUtc { get; set; }
}
