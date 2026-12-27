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

/// <summary>BG-179/BG-228: "leave this paper out on purpose", sent from the inbox, with a short reason.</summary>
public sealed record LeftOutRequest(bool LeftOut, string? Reason = null);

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
        services.TryAddScoped<SetPaperHeaderRow>();
        services.TryAddScoped<AddSkippedLine>();
        services.TryAddScoped<SavePaperTemplate>();
        services.TryAddScoped<GetPaperReview>();
        services.TryAddScoped<AddPaper>();
        services.TryAddScoped<SetPaperLeftOut>();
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
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return ApiErrors.Map(masker, ex);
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

        app.MapPost("/api/papers/{id:guid}/header-row", (Guid id, HeaderRowRequest request, SetPaperHeaderRow useCase,
                IPiiMasker masker, CancellationToken ct) => RunAsync(masker, async () =>
            {
                var paper = await useCase.HandleAsync(id, request.Line, ct);
                return new { paper.Id, paper.LayoutStage, paper.ReadyStage };
            })).WithName("SetPaperHeaderRow");

        app.MapPost("/api/papers/{id:guid}/skipped-lines/{line:int}", (Guid id, int line, SkippedLineEntry request,
                AddSkippedLine useCase, IPiiMasker masker, CancellationToken ct) => RunAsync(masker, async () =>
            {
                await useCase.HandleAsync(id, line, request, ct);
                return new { id, line };
            })).WithName("AddSkippedLine");

        app.MapDelete("/api/papers/{id:guid}/skipped-lines/{line:int}", (Guid id, int line,
                AddSkippedLine useCase, IPiiMasker masker, CancellationToken ct) => RunAsync(masker, async () =>
            {
                await useCase.RemoveAsync(id, line, ct);
                return new { id, line };
            })).WithName("RemoveSkippedLine");

        app.MapPost("/api/papers/{id:guid}/template", (Guid id, TemplateRequest request, SavePaperTemplate useCase,
                IPiiMasker masker, CancellationToken ct) => RunAsync(masker, async () =>
            {
                var paper = await useCase.HandleAsync(id, new SaveTemplateRequest(
                    request.TemplateId, request.Name, request.FieldMap, request.Options), ct);
                return new { paper.Id, paper.TemplateId, paper.LayoutStage, paper.ReadyStage };
            })).WithName("SavePaperTemplate");

        // BG-186: the screen passes the bank account it has picked, so the check screen runs the
        // same checks Add runs and says Add's own sentence when the paper would be refused.
        app.MapGet("/api/papers/{id:guid}/review", (Guid id, Guid? bankAccountId, int[]? leftOut, GetPaperReview useCase,
                IPiiMasker masker, CancellationToken ct)
            => RunAsync(masker, () => useCase.HandleAsync(id, bankAccountId, ct, leftOut))).WithName("GetPaperReview");

        app.MapPost("/api/papers/{id:guid}/add", (Guid id, AddPaperRequest request, AddPaper useCase, IPiiMasker masker,
                CancellationToken ct) => RunAsync(masker, () => useCase.HandleAsync(id, request, ct)))
            .WithName("AddPaper");

        // BG-179 backend half and BG-228: "left out on purpose" is stored per paper with its reason,
        // so the server counts it as handled too. Turning it back off restores the paper to the inbox,
        // but only while no year is locked.
        app.MapPost("/api/papers/{id:guid}/left-out", (Guid id, LeftOutRequest request, SetPaperLeftOut useCase,
                IPiiMasker masker, CancellationToken ct) => RunAsync(masker, async () =>
            {
                var paper = await useCase.HandleAsync(id, request.LeftOut, request.Reason, ct);
                return new { paper.Id, paper.LeftOutOnPurpose, paper.LeftOutReason, paper.Status };
            })).WithName("SetPaperLeftOut");
    }

    internal static async Task<IResult> RunAsync<T>(IPiiMasker masker, Func<Task<T>> action)
        => await ApiErrors.RunAsync(masker, action);
}

/// <summary>Which line of the preview's header lines names the columns, counted from 0.</summary>
public sealed record HeaderRowRequest(int Line);
