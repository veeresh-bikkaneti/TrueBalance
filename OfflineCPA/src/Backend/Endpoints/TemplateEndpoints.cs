using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record RenameTemplateRequest(string? Name = null,
    IReadOnlyDictionary<string, FieldMapEntry?>? FieldMap = null, PaperOptions? Options = null);

public sealed record TemplateRow(Guid Id, string Name, string KindId, PaperFormat Format, int TimesUsed,
    DateTime? LastUsedUtc, bool LayoutConfirmed);

/// <summary>
/// The saved paper templates, under Setup. Rename, correct the columns (BG-216) and delete; delete
/// asks in the page, not with confirm().
/// </summary>
public sealed class TemplateEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<GetTemplateFix>();
        services.AddScoped<UpdateTemplate>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/templates", async (string? kind, [FromServices] IPaperTemplateStore store,
                [FromServices] IEnumerable<IPaperKind> kinds, CancellationToken ct) =>
        {
            // BG-163: no kind means every kind, so a saved trip log or receipt template shows up too.
            var saved = new List<PaperTemplate>();
            foreach (var id in kind is null ? kinds.Select(k => k.Id) : [kind])
                saved.AddRange(await store.ListByKindAsync(id, ct));
            return Results.Ok(saved
                .Select(t => new TemplateRow(t.Id, t.Name, t.KindId, t.Format, t.TimesUsed,
                    t.LastUsedUtc, t.LayoutConfirmed))
                .OrderByDescending(t => t.LastUsedUtc).ToList());
        }).WithName("GetTemplates");

        app.MapGet("/api/templates/{id:guid}", async (Guid id, [FromServices] GetTemplateFix fix, CancellationToken ct)
            => Results.Ok(await fix.HandleAsync(id, ct))).WithName("GetTemplate");

        // BG-216: the same route renames and corrects. A field map goes through the save path's own
        // check, and the paper in that layout is re-read afterwards, so nothing posted ever changes.
        app.MapPut("/api/templates/{id:guid}", (Guid id, RenameTemplateRequest request, [FromServices] UpdateTemplate update,
                IPiiMasker masker, CancellationToken ct)
            => PaperEndpoints.RunAsync(masker, async () =>
            {
                var updated = await update.HandleAsync(id, new UpdateTemplateRequest(request.Name, request.FieldMap, request.Options), ct);
                return new { updated.Id, updated.Name, updated.KindId, updated.Format, updated.FieldMap, updated.Options,
                    updated.Papers, paperId = updated.NewestPaper?.Id };
            })).WithName("RenameTemplate");

        app.MapDelete("/api/templates/{id:guid}", (Guid id, [FromServices] IPaperTemplateStore store, IPiiMasker masker,
                CancellationToken ct)
            => PaperEndpoints.RunAsync(masker, async () =>
            {
                if (await store.FindAsync(id, ct) is null)
                    throw new LedgerRuleException("That template is not saved.");
                await store.DeleteAsync(id, ct);
                await store.SaveChangesAsync(ct);
                return new { deleted = true };
            })).WithName("DeleteTemplate");
    }
}
