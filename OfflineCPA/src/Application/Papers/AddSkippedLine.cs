using Application.Interfaces;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Papers;

/// <summary>What the person typed. Nothing here is read from the line itself.</summary>
public sealed record SkippedLineEntry(DateOnly? Date, string? Description, bool? MoneyIn, decimal? Amount);

/// <summary>A line typed in by hand, as the check screen lists it. Line is its place above the header.</summary>
public sealed record HandLine(int Line, DateOnly Date, string Description, decimal Amount);

/// <summary>
/// BG-286: a line above the header is added by hand. The row joins the paper's other rows, so it goes through
/// the same checks, the same repeat rule and the same Add as they do. Nothing is posted here.
/// </summary>
public sealed class AddSkippedLine(IPaperStore papers, IPiiMasker masker, IEnumerable<IPaperKindDestination> destinations)
{
    private const int LongestDescription = 200;

    /// <summary>The typed lines still in use. A typed line whose place is no longer skipped is not one of them.</summary>
    public static IReadOnlyList<HandLine> Typed(PaperDocument model)
        => Skipped(model).SelectMany((above, i) => model.HandRows.Where(r => r.IsFor(above)).Take(1)
            .Select(r => new HandLine(i, r.Date, r.Description, r.Amount))).ToList();

    /// <summary>Takes a typed line back, so a slip is typed again instead of carried into the books.</summary>
    public async Task RemoveAsync(Guid id, int line, CancellationToken ct = default)
    {
        var (paper, model, above) = await OpenAsync(id, line, ct);
        var kept = model.HandRows.Where(r => !r.IsFor(above)).ToList();
        if (kept.Count == model.HandRows.Count) throw new LedgerRuleException("That line was not typed in by hand.");
        paper.MaskedModelJson = Papers.SerializeModel(model with { HandRows = kept });
        await papers.SaveChangesAsync(ct);
    }

    public async Task HandleAsync(Guid id, int line, SkippedLineEntry entry, CancellationToken ct = default)
    {
        var (paper, model, above) = await OpenAsync(id, line, ct);
        if (model.HandRows.Any(r => r.IsFor(above)))
            throw new LedgerRuleException("That line is already in the list to check.");

        if (entry.Date is not { } date) throw new LedgerRuleException("Type the date.");
        if (string.IsNullOrWhiteSpace(entry.Description)) throw new LedgerRuleException("Say what the line was for.");
        if (entry.MoneyIn is not { } moneyIn) throw new LedgerRuleException("Choose money in or money out.");
        if (entry.Amount is not { } amount || amount <= 0 || amount != decimal.Round(amount, 2))
            throw new LedgerRuleException("Type an amount above 0, with at most 2 decimal places.");
        var description = masker.Mask(entry.Description.Trim());
        if (description.Length > LongestDescription)
            throw new LedgerRuleException($"The description is longer than {LongestDescription} characters.");

        var row = HandRow.From(above, date, description, moneyIn ? amount : -amount);
        paper.MaskedModelJson = Papers.SerializeModel(model with { HandRows = model.HandRows.Append(row).ToList() });
        await papers.SaveChangesAsync(ct);
    }

    private async Task<(PaperRecord Paper, PaperDocument Model, IReadOnlyList<PaperCell> Above)> OpenAsync(Guid id, int line, CancellationToken ct)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        // BG-306: the question Add asks. Marked added with no rows on file means Add will stage them again.
        var destination = destinations.FirstOrDefault(d => d.KindId == paper.KindId);
        if (paper.ReadyStage == PaperStageState.Done
            && (destination is null || await destination.AlreadyDeliveredAsync(paper, ct) is not null))
            throw new LedgerRuleException("This paper was already added, so its rows stay as they are.");
        var model = Papers.ModelFor(paper) ?? throw new LedgerRuleException("That paper could not be read.");
        var skipped = Skipped(model);
        if (paper.KindId != "statement" || line < 0 || line >= skipped.Count)
            throw new LedgerRuleException("That line is not one of the skipped lines.");
        return (paper, model, skipped[line]);
    }

    private static IReadOnlyList<IReadOnlyList<PaperCell>> Skipped(PaperDocument model)
        => model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()?.SkippedAbove ?? [];
}
