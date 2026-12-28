using System.Globalization;
using System.Text;
using Application.Backups;
using Application.Interfaces;

namespace Application.Support;

/// <summary>Where a support file is kept: inside the app's own data folder.</summary>
public interface ISupportFileStore
{
    /// <summary>Writes the text to a new file and returns its full path.</summary>
    Task<string> SaveAsync(string fileName, string content, CancellationToken ct = default);
}

public sealed record SaveSupportFileResult(string Path);

/// <summary>
/// Writes a small text file a person can read and then attach to a help request. It is an
/// allowlist: app version, operating system, books schema id and the error journal. No books
/// data is read. The app sends nothing; the file stays on this PC.
/// </summary>
public sealed class SaveSupportFile(
    ErrorJournal journal,
    IBackupPaths paths,
    Func<IBooksSummaryStore> books,
    IPiiMasker masker,
    ISupportFileStore store,
    IClock clock)
{
    public async Task<SaveSupportFileResult> HandleAsync(CancellationToken ct = default)
    {
        var text = new StringBuilder()
            .AppendLine("TrueBalance support file")
            .AppendLine("Read it before you share it. It holds no books data.")
            .AppendLine()
            .AppendLine($"App version: {paths.AppVersion}")
            .AppendLine($"Operating system: {Environment.OSVersion.VersionString}")
            .AppendLine($"Books schema: {SchemaId()}")
            .AppendLine()
            .AppendLine("Errors since the app started (newest last):");

        var errors = journal.Recent();
        if (errors.Count == 0)
        {
            text.AppendLine("none recorded");
        }

        foreach (var error in errors)
        {
            // The line is built from types and method names; the masker is a second layer.
            var at = error.AtUtc.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            text.AppendLine($"{at} {masker.Mask($"{error.ExceptionType} at {error.Location}")}");
        }

        var name = $"support-{clock.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}.txt";
        return new SaveSupportFileResult(await store.SaveAsync(name, text.ToString(), ct));
    }

    /// <summary>A support file must still be written when the books will not open.</summary>
    private string SchemaId()
    {
        try
        {
            return books().LatestSchemaId();
        }
        catch (Exception)
        {
            return "unavailable";
        }
    }
}
