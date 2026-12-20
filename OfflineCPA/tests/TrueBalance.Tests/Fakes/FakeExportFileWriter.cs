using Application.Interfaces;

namespace TrueBalance.Tests.Fakes;

/// <summary>
/// BG-149 test double: writes exports to a temp folder under the test root instead of
/// the real Documents folder, and returns the full path like the real writer.
/// </summary>
public sealed class FakeExportFileWriter(string root) : IExportFileWriter
{
    public Task<string> WriteAsync(string fileName, byte[] content, CancellationToken ct = default)
    {
        var folder = Path.Combine(root, "exports");
        Directory.CreateDirectory(folder);
        var safeName = Path.GetFileName(fileName);
        var candidate = Path.Combine(folder, safeName);
        for (var i = 1; File.Exists(candidate); i++)
            candidate = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(safeName)}-{i}{Path.GetExtension(safeName)}");
        File.WriteAllBytes(candidate, content);
        return Task.FromResult(candidate);
    }
}
