using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Application.Uploads;
using Domain.Entities;
using Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

public sealed record SetKindRequest(string KindId);

public sealed record TemplateRequest(Guid? TemplateId, string? Name, IReadOnlyDictionary<string, FieldMapEntry?>? FieldMap,
    PaperOptions? Options);

/// <summary>
/// The paper inbox routes. All behind the launch-token lock; every response carries masked
/// text only, and while the books are locked every route returns "Unlock the books first."
/// </summary>
public sealed class PaperEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<IngestPapers>();
        services.TryAddScoped<GetPaperInbox>();
        services.TryAddScoped<GetPaperPreview>();
        services.TryAddScoped<SetPaperKind>();
        services.TryAddScoped<SavePaperTemplate>();
        services.TryAddScoped<GetPaperReview>();
        services.TryAddScoped<AddPaper>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/papers", async (
            IFormFileCollection files,
            IngestPapers useCase,
            IPiiMasker masker,
            CancellationToken ct) =>
        {
            if (files is null || files.Count == 0)
                return Results.BadRequest(new { error = "No file uploaded." });
            var uploads = files.Select(f => new PaperUpload(f.OpenReadStream(), f.Length, f.FileName, f.ContentType)).ToList();
            try
            {
                var ids = await useCase.HandleAsync(uploads, ct);
                return Results.Ok(new { ids });
            }
            catch (VaultLockedException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (InvalidUploadException ex)
            {
                return Results.BadRequest(new { error = masker.Mask(ex.Message) });
            }
            finally
            {
                foreach (var u in uploads) await u.Content.DisposeAsync();
            }
        }).WithName("UploadPapers").DisableAntiforgery();

        app.MapGet("/api/papers", async (GetPaperInbox useCase, CancellationToken ct)
            => Results.Ok(await useCase.HandleAsync(ct))).WithName("GetPapers");

        // No `async` on this lambda: it hands back RunAsync's task as it is. An `async` here
        // returns Task<Task<IResult>>, which ASP.NET serializes as {"result":{},"status":5,...}
        // instead of the rows, so the paper detail panel never fills (BG-127).
        app.MapGet("/api/papers/{id:guid}/preview", (Guid id, int rows, GetPaperPreview useCase, IPiiMasker masker,
                CancellationToken ct) => RunAsync(masker, () => useCase.HandleAsync(id, rows, ct)))
            .WithName("GetPaperPreview");

        app.MapPost("/api/papers/{id:guid}/kind", (Guid id, SetKindRequest request, SetPaperKind useCase, IPiiMasker masker,
                CancellationToken ct) => RunAsync(masker, async () =>
            {
                var paper = await useCase.HandleAsync(id, request.KindId, ct);
                return new { paper.Id, paper.KindId, paper.LayoutStage, paper.ReadyStage, paper.TemplateId };
            })).WithName("SetPaperKind");

        app.MapPost("/api/papers/{id:guid}/template", (Guid id, TemplateRequest request, SavePaperTemplate useCase,
                IPiiMasker masker, CancellationToken ct) => RunAsync(masker, async () =>
            {
                var paper = await useCase.HandleAsync(id, new SaveTemplateRequest(
                    request.TemplateId, request.Name, request.FieldMap, request.Options), ct);
                return new { paper.Id, paper.TemplateId, paper.LayoutStage, paper.ReadyStage };
            })).WithName("SavePaperTemplate");

        app.MapGet("/api/papers/{id:guid}/review", (Guid id, GetPaperReview useCase, IPiiMasker masker, CancellationToken ct)
            => RunAsync(masker, () => useCase.HandleAsync(id, ct))).WithName("GetPaperReview");

        app.MapPost("/api/papers/{id:guid}/add", (Guid id, AddPaperRequest request, AddPaper useCase, IPiiMasker masker,
                CancellationToken ct) => RunAsync(masker, () => useCase.HandleAsync(id, request, ct)))
            .WithName("AddPaper");
    }

    internal static async Task<IResult> RunAsync<T>(IPiiMasker masker, Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (VaultLockedException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (LedgerRuleException ex)
        {
            return Results.BadRequest(new { error = masker.Mask(ex.Message) });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(new { error = "Someone else changed this item first. Reload and try again." });
        }
    }
}
