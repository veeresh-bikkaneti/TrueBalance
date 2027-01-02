using Application.Imports;
using Application.Interfaces;
using Application.Papers;
using Application.Uploads;

namespace Backend.Endpoints;

/// <summary>
/// The upload route stores the file and queues it for import. Nothing is parsed
/// or posted here, and neither the client file name nor the stored path reaches
/// the database (ADR 0010). A tax form (W-2, W-9) is kept as a masked copy only
/// (TD-181/TD-182): its original bytes are never stored.
/// </summary>
public static class UploadEndpoints
{
    public static void MapUploadEndpoints(this WebApplication app)
    {
        app.MapPost("/api/upload", async (
            IFormFile file,
            IDocumentVault vault,
            IEnumerable<IStatementImporter> importers,
            IPiiMasker masker,
            QueueImport queue,
            IngestPapers papers,
            CancellationToken cancellationToken) =>
        {
            if (file == null || file.Length == 0)
            {
                return Results.BadRequest(new { error = "No file uploaded." });
            }

            StoredUpload stored;
            try
            {
                using var buffer = new MemoryStream();
                await file.OpenReadStream().CopyToAsync(buffer, cancellationToken);
                var bytes = buffer.ToArray();
                if (await papers.KeepTaxFormAsync(bytes, file.FileName, file.ContentType, cancellationToken) is { } formId)
                    return Results.Ok(new { message = "Tax form kept as a masked copy.", id = formId });

                stored = await vault.SaveAsync(
                    new MemoryStream(bytes),
                    bytes.Length,
                    file.FileName,
                    file.ContentType,
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Upload messages quote parts of the input, so the one mapper masks them
                // before they reach a response body.
                return ApiErrors.Map(masker, ex);
            }

            if (importers.Any(i => i.SupportsExtension(stored.Extension)))
            {
                var batchId = await queue.HandleAsync(stored.Id, stored.Extension, cancellationToken, file.FileName);
                return Results.Ok(new { message = "File stored locally and queued for import.", id = stored.Id, importBatchId = batchId });
            }

            return Results.Ok(new { message = "File uploaded securely to local user-assets.", id = stored.Id });
        })
        .WithName("UploadFile")
        .DisableAntiforgery();
    }
}
