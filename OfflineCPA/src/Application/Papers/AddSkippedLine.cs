using Application.Interfaces;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Papers;

/// <summary>What the person typed. Nothing here is read from the line itself.</summary>
public sealed record SkippedLineEntry(DateOnly? Date, string? Description, bool? MoneyIn, decimal? Amount);

/// <summary>
/// BG-286: a line above the header is added by hand. The row joins the paper's other rows, so it goes through
/// the same checks, the same repeat rule and the same Add as they do. Nothing is posted here.
/// </summary>
public sealed class AddSkippedLine(IPaperStore papers, IPiiMasker masker)
{
    private const int LongestDescription = 200;

    public async Task HandleAsync(Guid id, int line, SkippedLineEntry entry, CancellationToken ct = default)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        if (paper.ReadyStage == PaperStageState.Done)
            throw new LedgerRuleException("This paper was already added, so its rows stay as they are.");
        var model = Papers.ModelFor(paper) ?? throw new LedgerRuleException("That paper could not be read.");
        var skipped = model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()?.SkippedAbove ?? [];
        if (paper.KindId != "statement" || line < 0 || line >= skipped.Count)
            throw new LedgerRuleException("That line is not one of the skipped lines.");
        if (model.HandRows.Any(r => r.IsFor(skipped[line])))
            throw new LedgerRuleException("That line is already in the list to check.");

        if (entry.Date is not { } date) throw new LedgerRuleException("Type the date.");
        if (string.IsNullOrWhiteSpace(entry.Description)) throw new LedgerRuleException("Say what the line was for.");
        if (entry.MoneyIn is not { } moneyIn) throw new LedgerRuleException("Choose money in or money out.");
        if (entry.Amount is not { } amount || amount <= 0 || amount != decimal.Round(amount, 2))
            throw new LedgerRuleException("Type an amount above 0, with at most 2 decimal places.");
        var description = masker.Mask(entry.Description.Trim());
        if (description.Length > LongestDescription)
            throw new LedgerRuleException($"The description is longer than {LongestDescription} characters.");

        var row = HandRow.From(skipped[line], date, description, moneyIn ? amount : -amount);
        paper.MaskedModelJson = Papers.SerializeModel(model with { HandRows = model.HandRows.Append(row).ToList() });
        await papers.SaveChangesAsync(ct);
    }
}
