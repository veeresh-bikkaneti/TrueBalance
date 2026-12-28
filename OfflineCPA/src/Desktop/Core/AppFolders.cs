namespace TrueBalance.Desktop;

/// <summary>
/// Where the app keeps its files on this PC. Pure: it joins paths, nothing more.
/// </summary>
public static class AppFolders
{
    public const string AppFolderName = "TrueBalance";

    /// <summary>The app's data folder: %LOCALAPPDATA%\TrueBalance.</summary>
    public static string DataFolder(string localAppDataBase) =>
        Path.Combine(localAppDataBase, AppFolderName);

    /// <summary>The browser's own files (cache, cookies) live under the data folder.</summary>
    public static string WebView2Folder(string dataFolder) =>
        Path.Combine(dataFolder, "WebView2");

    public static string LogsFolder(string dataFolder) =>
        Path.Combine(dataFolder, "logs");

    /// <summary>A throwaway data folder for --self-test, under the system temp folder.</summary>
    public static string SelfTestFolder(string tempBase, string id) =>
        Path.Combine(tempBase, $"TrueBalance-selftest-{id}");

    /// <summary>Command line for the self-test host: its exports stay in the folder, not in Documents.</summary>
    public static string[] SelfTestArgs(string selfTestFolder) =>
        new[] { "--Exports:Directory=" + Path.Combine(selfTestFolder, "exports") };
}
