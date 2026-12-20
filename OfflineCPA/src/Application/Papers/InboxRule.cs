using Domain.Entities;

namespace Application.Papers;

/// <summary>BG-154: one rule for "unimported", shared by the report readiness and the year close.</summary>
public static class InboxRule
{
    /// <summary>
    /// A paper is unimported until Add set its ready stage to Done and its status to Ready.
    /// Mirrors the Close-the-year screen, which counts a paper whose ready stage is not done.
    /// </summary>
    /// <summary>
    /// BG-179: a paper the person left out on purpose is handled, even though Add never ran on it.
    /// The flag is stored on the paper, not held on the screen, so Home, the year close and the
    /// reports readiness all agree with what the person decided.
    /// </summary>
    public static bool IsUnimported(PaperRecord paper) =>
        !paper.LeftOutOnPurpose && (paper.ReadyStage != PaperStageState.Done || paper.Status != "Ready");
}
