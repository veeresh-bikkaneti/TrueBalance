using Application.Interfaces;
using Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Infrastructure.Reporting;

/// <summary>
/// Writes export files to the configured exports folder (default
/// %USERPROFILE%\Documents\TrueBalance\Exports) with an owner-only ACL, the same
/// protection as the books folder. BG-149: the backend owns the file write; the
/// screen shows "Saved to <path>" only from this response.
/// </summary>
public sealed class ExportFileWriter(IOptions<ExportOptions> options) : IExportFileWriter
{
    public async Task<string> WriteAsync(string fileName, byte[] content, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("A file name is required.", nameof(fileName));
        if (content is null || content.Length == 0)
            throw new InvalidOperationException("The export produced no bytes; nothing was saved.");

        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName))
            throw new ArgumentException("A file name is required.", nameof(fileName));

        var folder = options.Value.Directory;
        Directory.CreateDirectory(folder);
        if (OperatingSystem.IsWindows())
        {
            // Owner-only ACL, same as the books folder (DesktopData.EnsureFolder).
            var info = new DirectoryInfo(folder);
            var security = new System.Security.AccessControl.DirectorySecurity();
            security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                System.Security.AccessControl.PropagationFlags.None,
                System.Security.AccessControl.AccessControlType.Allow));
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            info.SetAccessControl(security);
        }

        var path = Path.Combine(folder, safeName);
        // A name collision gets a numeric suffix rather than silently overwriting.
        var candidate = path;
        for (var i = 1; File.Exists(candidate); i++)
            candidate = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(safeName)}-{i}{Path.GetExtension(safeName)}");

        await File.WriteAllBytesAsync(candidate, content, ct);

        // Verify the file landed and is non-empty before anyone says "saved".
        var written = new FileInfo(candidate);
        if (!written.Exists || written.Length == 0)
        {
            try { File.Delete(candidate); } catch (IOException) { }
            throw new InvalidOperationException("The export file could not be saved to disk.");
        }

        return written.FullName;
    }
}
