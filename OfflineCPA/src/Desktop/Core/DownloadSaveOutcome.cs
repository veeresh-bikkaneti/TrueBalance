using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrueBalance.Desktop;

/// <summary>
/// Pure helper for building the host-to-page <c>tb-download-result</c> WebView2 message
/// and verifying that a completed download actually exists on disk.
/// </summary>
public static class DownloadSaveOutcome
{
    public const string MessageType = "tb-download-result";
    public const string DefaultFileName = "TrueBalance export";
    public const string SaveFailedMessage = "The file could not be saved to disk.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string ResolveInitialFileName(string? suggestedFilePath)
    {
        if (string.IsNullOrWhiteSpace(suggestedFilePath))
        {
            return DefaultFileName;
        }

        // WebView2 hands over a Windows-style path; normalize the separators first so the
        // file name resolves the same on every OS Path.GetFileName runs on.
        var fileName = Path.GetFileName(suggestedFilePath.Replace('\\', '/'));
        return string.IsNullOrWhiteSpace(fileName) ? DefaultFileName : fileName;
    }

    public static string CancelledJson()
        => JsonSerializer.Serialize(
            new DownloadResultPayload(MessageType, Ok: false, Cancelled: true),
            JsonOptions);

    public static string FailedJson(string? error = null)
        => JsonSerializer.Serialize(
            new DownloadResultPayload(
                MessageType,
                Ok: false,
                Cancelled: false,
                Error: string.IsNullOrWhiteSpace(error) ? SaveFailedMessage : error),
            JsonOptions);

    /// <summary>
    /// Builds the result message for a download that finished. Reports <c>ok: true</c>
    /// with the real path, folder, and file name only when the download completed and
    /// the file exists on disk.
    /// </summary>
    public static string VerifySavedFileJson(string? filePath, bool downloadCompleted)
    {
        if (!downloadCompleted || string.IsNullOrWhiteSpace(filePath))
        {
            return FailedJson();
        }

        try
        {
            var fullPath = Path.GetFullPath(filePath);
            if (!File.Exists(fullPath))
            {
                return FailedJson();
            }

            var folder = Path.GetDirectoryName(fullPath) ?? string.Empty;
            var fileName = Path.GetFileName(fullPath);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return FailedJson();
            }

            return JsonSerializer.Serialize(
                new DownloadResultPayload(
                    MessageType,
                    Ok: true,
                    Path: fullPath,
                    Folder: folder,
                    FileName: fileName),
                JsonOptions);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
        {
            return FailedJson();
        }
    }

    private sealed record DownloadResultPayload(
        string Type,
        bool Ok,
        bool? Cancelled = null,
        string? Error = null,
        string? Path = null,
        string? Folder = null,
        string? FileName = null);
}
