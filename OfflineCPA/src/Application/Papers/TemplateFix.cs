using Application.Interfaces;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Papers;

/// <summary>One inbox paper whose layout a saved template already matches, newest first.</summary>
public sealed record TemplatePaperDto(Guid Id, string FileName, string Status, PaperStageState Layout, PaperStageState Ready);

/// <summary>
/// BG-216: a saved template with everything the check screen needs to open it for correction, plus
/// the papers it matches. The screen reuses the screen it already has; this is the data it loads.
/// </summary>
public sealed record TemplateFixDto(Guid Id, string Name, string KindId, PaperFormat Format,
    IReadOnlyDictionary<string, FieldMapEntry?> FieldMap, PaperOptions Options, IReadOnlyList<TemplatePaperDto> Papers)
{
    public TemplatePaperDto? NewestPaper => Papers.Count > 0 ? Papers[0] : null;
}

/// <summary>
/// BG-216: a saved template used to be renamable and deletable but never correctable, so a statement
/// read through a wrong map could only be fixed by deleting the template and mapping the paper again.
/// The correction reuses the save path's one validation rule, keeps the fingerprint (the headers did
/// not change), and never touches a record already posted: those keep the values they were added with.
/// </summary>
public sealed class GetTemplateFix(IPaperStore papers, IPaperTemplateStore templates)
{
    public async Task<TemplateFixDto> HandleAsync(Guid id, CancellationToken ct = default)
    {
        var template = await templates.FindAsync(id, ct) ?? throw new LedgerRuleException("That template is not saved.");
        return new TemplateFixDto(template.Id, template.Name, template.KindId, template.Format,
            FieldMapEntry.ParseFieldMap(template.FieldMapJson), PaperOptions.Parse(template.OptionsJson),
            await MatchingPapersAsync(papers, template, ct));
    }

    /// <summary>The papers whose layout fingerprint is this template's, newest first.</summary>
    internal static async Task<IReadOnlyList<TemplatePaperDto>> MatchingPapersAsync(IPaperStore papers,
        PaperTemplate template, CancellationToken ct)
    {
        var matches = new List<TemplatePaperDto>();
        foreach (var paper in (await papers.ListAsync(ct)).OrderByDescending(p => p.CreatedUtc))
        {
            if (paper.KindId != template.KindId || paper.Format != template.Format) continue;
            var table = Papers.DeserializeModel(paper.MaskedModelJson)?.Tables
                .OrderByDescending(t => t.Rows.Count).FirstOrDefault();
            if (table is null) continue;
            if (!string.Equals(PapersFingerprint.Compute(paper.Format, table), template.LayoutFingerprint,
                    StringComparison.Ordinal)) continue;
            matches.Add(new TemplatePaperDto(paper.Id, paper.FileName, paper.Status, paper.LayoutStage, paper.ReadyStage));
        }

        return matches;
    }
}

/// <summary>Everything a correction may change. A missing part is left as it was.</summary>
public sealed record UpdateTemplateRequest(string? Name = null,
    IReadOnlyDictionary<string, FieldMapEntry?>? FieldMap = null, PaperOptions? Options = null);

public sealed class UpdateTemplate(IPaperStore papers, IPaperTemplateStore templates, IEnumerable<IPaperKind> kinds,
    IPiiMasker masker)
{
    /// <exception cref="LedgerRuleException">No paper carries this layout, or the new map breaks the save rule.</exception>
    public async Task<TemplateFixDto> HandleAsync(Guid id, UpdateTemplateRequest request, CancellationToken ct = default)
    {
        var template = await templates.FindAsync(id, ct) ?? throw new LedgerRuleException("That template is not saved.");
        if (!string.IsNullOrWhiteSpace(request.Name))
        {
            template.Name = masker.Mask(request.Name.Trim());
        }

        if (request.FieldMap is not null || request.Options is not null)
        {
            var kind = kinds.FirstOrDefault(k => k.Id == template.KindId && k.Enabled)
                ?? throw new LedgerRuleException("That template is for another kind of paper.");
            var papers2 = await GetTemplateFix.MatchingPapersAsync(papers, template, ct);
            var newest = papers2.Count > 0 ? papers2[0] : null;
            if (newest is null)
            {
                throw new LedgerRuleException("No paper uses this layout yet, so there is nothing to fix.");
            }

            var paper = await papers.FindAsync(newest.Id, ct)
                ?? throw new LedgerRuleException("That paper is not in the inbox.");
            var table = Papers.DeserializeModel(paper.MaskedModelJson)?.Tables
                .OrderByDescending(t => t.Rows.Count).FirstOrDefault()
                ?? throw new LedgerRuleException("No table was found on this paper.");

            if (request.FieldMap is not null)
            {
                TemplateFieldMap.Check(kind, request.FieldMap, table.Headers);
                template.FieldMapJson = FieldMapEntry.ToJson(request.FieldMap);
            }

            if (request.Options is not null)
            {
                // BG-245: the same save gate the first save runs, so a correction cannot store
                // an amount layout that would silently read Signed later.
                request.Options.EnsureSupported();
                template.OptionsJson = request.Options.ToJson();
            }

            // The headers did not change, so the fingerprint stays: a paper in the same layout keeps matching.
            template.LayoutConfirmed = true;
        }

        await templates.SaveChangesAsync(ct);
        return new TemplateFixDto(template.Id, template.Name, template.KindId, template.Format,
            FieldMapEntry.ParseFieldMap(template.FieldMapJson), PaperOptions.Parse(template.OptionsJson),
            await GetTemplateFix.MatchingPapersAsync(papers, template, ct));
    }
}
