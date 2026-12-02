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
}
