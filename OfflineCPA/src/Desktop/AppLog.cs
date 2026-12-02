namespace TrueBalance.Desktop;

/// <summary>
/// The app's own small log, one file in the log folder under the data folder. No PII
/// is ever written here: messages are short and written by the app itself.
/// </summary>
internal static class AppLog
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Start(string logFolder) => _path = Path.Combine(logFolder, "desktop.log");

    public static void Info(string message) => Write("INFO ", message);

    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        lock (Gate)
        {
            if (_path is null)
            {
                return;
            }

            try
            {
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
            catch (IOException)
            {
                // A locked or full disk is not worth a second failure while the app is starting.
            }
        }
    }
}
