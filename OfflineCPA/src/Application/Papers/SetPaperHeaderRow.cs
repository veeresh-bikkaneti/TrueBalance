using Application.Papers.Headers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Papers;

/// <summary>BG-283: re-cuts a waiting paper at the header row the person picked. The layout is asked again.</summary>
public sealed class SetPaperHeaderRow(IPaperStore papers)
{
    public async Task<PaperRecord> HandleAsync(Guid id, int line, CancellationToken ct = default)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        if (paper.ReadyStage == PaperStageState.Done)
            throw new LedgerRuleException("This paper was already added, so its header row stays as it is.");
        var model = Papers.DeserializeModel(paper.MaskedModelJson)
            ?? throw new LedgerRuleException("That paper could not be read.");
        var table = model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()
            ?? throw new LedgerRuleException("This paper has no table, so it has no header row.");
        var picked = HeaderPick.Pick(table, line)
            ?? throw new LedgerRuleException("That row can't name the columns. Pick a row with at least two separate cells.");

        var tables = model.Tables.Select(t => ReferenceEquals(t, table) ? picked : t).ToList();
        var counted = HeaderRows.Warnings(model.Tables);
        paper.MaskedModelJson = Papers.SerializeModel(model with
        {
            Tables = tables,
            Warnings = HeaderRows.Warnings(tables).Concat(model.Warnings.Where(w => !counted.Contains(w))).ToList()
        });
        paper.TemplateId = null;
        paper.LayoutStage = PaperStageState.NeedsYou;
        paper.ReadyStage = PaperStageState.NotReached;
        await papers.SaveChangesAsync(ct);
        return paper;
    }
}
