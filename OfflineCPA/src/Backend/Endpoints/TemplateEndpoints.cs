using Application.Interfaces;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record RenameTemplateRequest(string Name);

public sealed record TemplateRow(Guid Id, string Name, string KindId, PaperFormat Format, int TimesUsed,
    DateTime? LastUsedUtc, bool LayoutConfirmed);

/// <summary>The saved paper templates, under Setup. Rename and delete; delete asks in the page, not with confirm().</summary>
public sealed class TemplateEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/templates", async (string? kind, [FromServices] IPaperTemplateStore store, CancellationToken ct)
            => Results.Ok((await store.ListByKindAsync(kind ?? "statement", ct))
                .Select(t => new TemplateRow(t.Id, t.Name, t.KindId, t.Format, t.TimesUsed,
                    t.LastUsedUtc, t.LayoutConfirmed))
                .OrderByDescending(t => t.LastUsedUtc).ToList())).WithName("GetTemplates");

        app.MapPut("/api/templates/{id:guid}", (Guid id, RenameTemplateRequest request, [FromServices] IPaperTemplateStore store,
                IPiiMasker masker, CancellationToken ct)
            => PaperEndpoints.RunAsync(masker, async () =>
            {
                var template = await store.FindAsync(id, ct)
                    ?? throw new LedgerRuleException("That template is not saved.");
                if (string.IsNullOrWhiteSpace(request.Name))
                    throw new LedgerRuleException("Give the template your own name.");
                template.Name = masker.Mask(request.Name.Trim());
                await store.SaveChangesAsync(ct);
                return new { template.Id, template.Name };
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
