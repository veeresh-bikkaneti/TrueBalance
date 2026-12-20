namespace Application.Interfaces;

/// <summary>
/// Port for writing an export file to disk under the user's Documents folder.
/// BG-149: the backend writes every export itself; the screen never relies on the
/// embedded browser's download handling. The audit entry is written only after
/// the file exists and its size is > 0.
/// </summary>
public interface IExportFileWriter
{
    /// <summary>
    /// Writes the bytes to a new file under Documents\TrueBalance\Exports and returns
    /// the full path. Throws when the write fails or the file is empty on disk.
    /// </summary>
    Task<string> WriteAsync(string fileName, byte[] content, CancellationToken ct = default);
}
