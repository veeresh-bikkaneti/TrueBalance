using System.Text;
using Application.Interfaces;
using Application.Privacy;
using Application.Uploads;
using Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backend.Endpoints;

/// <summary>Privacy-check summary. The screen asks with upload ids it already holds; no file name is accepted.</summary>
public sealed class PrivacyEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.TryAddScoped<GetPrivacyChecks>();
        services.TryAddSingleton<IUploadText, StoredUploadText>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/privacy/checks", GetAsync).WithName("GetPrivacyChecks");
    }

    private static async Task<IResult> GetAsync(
        string? uploads,
        GetPrivacyChecks useCase,
        CancellationToken cancellationToken)
    {
        if (!TryParse(uploads, out var ids))
        {
            return Results.BadRequest(new { error = "One of the upload ids could not be read." });
        }

        try
        {
            return Results.Ok(await useCase.HandleAsync(ids, cancellationToken));
        }
        catch (VaultLockedException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static bool TryParse(string? uploads, out List<Guid> ids)
    {
        ids = [];
        if (string.IsNullOrWhiteSpace(uploads))
        {
            return true;
        }

        foreach (var part in uploads.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Guid.TryParse(part, out var id))
            {
                return false;
            }

            ids.Add(id);
        }

        return true;
    }
}

/// <summary>Reads upload text with the statement and PDF parsers. Registered here so the host file stays untouched.</summary>
public sealed class StoredUploadText(IEnumerable<IStatementImporter> importers) : IUploadText
{
    public async Task<string?> ReadAsync(Stream content, string extension, CancellationToken cancellationToken)
    {
        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var pdf = importers.OfType<PdfFileParser>().FirstOrDefault() ?? new PdfFileParser();
            return await pdf.ExtractTextAsync(content, cancellationToken);
        }

        if (!IsStatementText(extension))
        {
            return null;
        }

        using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var text = await reader.ReadToEndAsync(cancellationToken);
        var importer = importers.FirstOrDefault(i => i.SupportsExtension(extension));
        if (importer is null)
        {
            return text;
        }

        try
        {
            await using var replay = new MemoryStream(Encoding.UTF8.GetBytes(text));
            await importer.ParseAsync(replay, null, cancellationToken);
        }
        catch (StatementParseException)
        {
            // A W-9 or W-2 is not a statement. The text is still checked.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Parser messages can quote the file, so none of them is kept.
        }

        return text;
    }

    private static bool IsStatementText(string extension) =>
        extension.Equals(".csv", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".ofx", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".qfx", StringComparison.OrdinalIgnoreCase);
}
