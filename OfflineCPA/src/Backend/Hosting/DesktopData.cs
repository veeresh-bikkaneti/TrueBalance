using System.Security.AccessControl;
using System.Security.Principal;

namespace Backend.Hosting;

/// <summary>
/// The per-user data folder behind the Windows app: everything the app writes
/// on this machine lives under here, and nothing is written next to the exe.
/// </summary>
public static class DesktopData
{
    public const string AppFolderName = "TrueBalance";

    /// <summary>The command-line switch that picks the data folder: <c>--data-folder &lt;full path&gt;</c>.</summary>
    public const string FolderArgument = "--data-folder";

    /// <summary>The environment variable that picks the data folder. The argument wins over it.</summary>
    public const string FolderEnvironmentVariable = "TRUEBALANCE_DATA_FOLDER";

    /// <summary>%LOCALAPPDATA%\TrueBalance, the default data folder.</summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName);

    /// <summary>The encrypted SQLite books file under the data folder.</summary>
    public static string DatabaseFile(string folder) => Path.Combine(folder, "truebalance.db");

    /// <summary>The rolling log folder under the data folder.</summary>
    public static string LogsFolder(string folder) => Path.Combine(folder, "logs");

    /// <summary>The fingerprint key file under the data folder.</summary>
    public static string FingerprintKeyFile(string folder) => Path.Combine(folder, "pii-fingerprint.key");

    /// <summary>The uploads folder under the data folder.</summary>
    public static string UploadsFolder(string folder) => Path.Combine(folder, "user-assets");

    /// <summary>The built screens the app serves, copied under the data folder.</summary>
    public static string ScreensPath(string folder) => Path.Combine(folder, "screens");

    /// <summary>The seed charts and tax maps the app reads, copied under the data folder.</summary>
    public static string ContentPath(string folder) => Path.Combine(folder, "content");

    /// <summary>
    /// Works out the folder the user picked, or null when nothing is set. The argument wins over the
    /// environment variable. An empty value counts as not set. A relative path is refused, and a folder
    /// that cannot be created or written is refused too: nothing falls back to the default silently.
    /// The folder is created and probed here, so a bad choice fails before any log or book is opened.
    /// </summary>
    public static string? ResolveOverride(IReadOnlyList<string> args, string? environmentValue)
    {
        var chosen = ArgumentValue(args) ?? Clean(environmentValue);
        if (chosen is null)
        {
            return null;
        }

        if (!Path.IsPathFullyQualified(chosen))
        {
            throw new DataFolderException(
                "The data folder must be a full path, such as C:\\TrueBalance-QA.");
        }

        var folder = Path.GetFullPath(chosen);
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DataFolderException(
                "TrueBalance cannot write to the data folder you chose. Pick a folder you can write to.");
        }

        return folder;
    }

    /// <summary>
    /// Copies the seed charts and tax maps that ship beside the running Backend into the data folder,
    /// then the built screens. Run once at startup, before the host reads either of them.
    /// </summary>
    public static void CopyShippedFiles(string shippedBase, string folder)
    {
        foreach (var name in new[] { "Seed", "tax-maps" })
        {
            var source = Path.Combine(shippedBase, name);
            if (Directory.Exists(source))
            {
                CopyTree(source, Path.Combine(ContentPath(folder), name));
            }
        }

        var screens = Path.Combine(shippedBase, "wwwroot");
        if (Directory.Exists(screens))
        {
            CopyTree(screens, ScreensPath(folder));
        }
    }

    /// <summary>
    /// Creates the folder when missing so that only the current Windows user can
    /// reach it: inherited ACL entries are removed and one full-control rule for
    /// the current user replaces them
    /// [High 2/2: DirectoryInfo.GetAccessControl/AddAccessRule/SetAccessControl,
    /// learn.microsoft.com/dotnet/api/system.io.directoryinfo.setaccesscontrol].
    /// </summary>
    public static string EnsureFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        if (OperatingSystem.IsWindows())
        {
            var info = new DirectoryInfo(folder);
            var security = new DirectorySecurity();
            security.AddAccessRule(new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User!,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            info.SetAccessControl(security);
        }

        return folder;
    }

    private static string? ArgumentValue(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            var prefix = FolderArgument + "=";
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return Clean(arg[prefix.Length..]);
            }

            if (arg.Equals(FolderArgument, StringComparison.OrdinalIgnoreCase))
            {
                return i + 1 < args.Count ? Clean(args[i + 1]) : null;
            }
        }

        return null;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void CopyTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyTree(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}

/// <summary>A data folder choice that cannot be used. The message is a plain sentence, safe to show.</summary>
public sealed class DataFolderException(string message) : Exception(message);
