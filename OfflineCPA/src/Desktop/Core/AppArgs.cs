using System.Reflection;
using System.Text;

namespace TrueBalance.Desktop;

/// <summary>The command line, parsed once at start.</summary>
public sealed record AppArgs(bool IsSelfTest)
{
    public const string SelfTestFlag = "--self-test";

    public static AppArgs Parse(IEnumerable<string> args) =>
        new(args.Contains(SelfTestFlag, StringComparer.Ordinal));
}

/// <summary>
/// Desktop mode always opens the encrypted SQLite file. A .env file and
/// ConnectionStrings:DefaultConnection are ignored. One plain line is logged
/// when either is present; the line never includes the setting's value.
/// </summary>
public static class DesktopLaunch
{
    public const string ConnectionKey = "ConnectionStrings:DefaultConnection";
    public const string IgnoredSettingLine =
        "Desktop mode ignored a database setting and opened the encrypted books file.";

    public static DesktopLaunchScope Open(string[] args, string screensFolder, ICollection<string> log, string? envDirectory = null)
    {
        if (HasStrayDatabaseSetting(args, envDirectory ?? Directory.GetCurrentDirectory()))
        {
            log.Add(IgnoredSettingLine);
        }

        return new DesktopLaunchScope(ArgsForHost(args, screensFolder));
    }

    public static bool HasStrayDatabaseSetting(IEnumerable<string> args, string envDirectory)
    {
        if (File.Exists(Path.Combine(envDirectory, ".env")))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")))
        {
            return true;
        }

        return args.Any(IsConnectionArg);
    }

    private static string[] ArgsForHost(string[] args, string screensFolder)
    {
        var kept = new List<string>(args.Length + 2);
        foreach (var arg in args)
        {
            if (!IsConnectionArg(arg) && !IsWebRootArg(arg))
            {
                kept.Add(arg);
            }
        }

        // Last source wins. An empty connection string is what BackendHost
        // treats as "no Postgres", including a value DotEnv just copied out
        // of .env. The screens folder is not the wwwroot beside the exe.
        kept.Add("--" + ConnectionKey + "=");
        kept.Add("webroot=" + screensFolder);
        return kept.ToArray();
    }

    private static bool IsConnectionArg(string arg)
    {
        var text = arg.TrimStart('-', '/');
        return text.StartsWith(ConnectionKey, StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("ConnectionStrings__DefaultConnection", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWebRootArg(string arg)
    {
        var text = arg.TrimStart('-', '/');
        return text.StartsWith("webroot=", StringComparison.OrdinalIgnoreCase)
            || text.Equals("webroot", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Holds the process settings Build reads, then puts them back. DotEnv only
/// fills a variable that is null, so an empty connection string blocks .env.
/// </summary>
public sealed class DesktopLaunchScope : IDisposable
{
    private readonly string? _connection;
    private readonly string? _webRoot;
    private bool _disposed;

    internal DesktopLaunchScope(string[] args)
    {
        Args = args;
        _connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        _webRoot = Environment.GetEnvironmentVariable("ASPNETCORE_WEBROOT");
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "");
        Environment.SetEnvironmentVariable("ASPNETCORE_WEBROOT", WebRootFrom(args));
    }

    public string[] Args { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", _connection);
        Environment.SetEnvironmentVariable("ASPNETCORE_WEBROOT", _webRoot);
    }

    private static string WebRootFrom(string[] args)
    {
        var arg = args.Last(a => a.StartsWith("webroot=", StringComparison.OrdinalIgnoreCase));
        return arg["webroot=".Length..];
    }
}

/// <summary>
/// The built screens ("screens/...") and the seed charts and tax maps ("content/...")
/// live inside the assembly. They are written under the data folder, never beside the exe.
/// </summary>
public static class EmbeddedScreens
{
    public const string Prefix = "screens/";

    public static string Materialize(Assembly assembly, string destinationFolder) =>
        Materialize(Resources(assembly), destinationFolder);

    /// <summary>Unpacks the seed charts and tax maps ("content/..."); returns the folder that holds them.</summary>
    public static string MaterializeContent(Assembly assembly, string destinationFolder) =>
        MaterializeContentFrom(Resources(assembly), destinationFolder);

    public static string MaterializeContentFrom(IEnumerable<(string Name, Func<Stream> Open)> resources, string destinationFolder) =>
        Extract(resources, destinationFolder, "content", requiredFile: "household.json",
            missing: "The app's chart and tax files are not inside the program.");

    public static string Materialize(IEnumerable<(string Name, Func<Stream> Open)> resources, string destinationFolder) =>
        Extract(resources, destinationFolder, "screens", requiredFile: "index.html",
            missing: "The app's screens are not inside the program.");

    private static IEnumerable<(string Name, Func<Stream> Open)> Resources(Assembly assembly) =>
        assembly.GetManifestResourceNames().Select(name =>
            (name, (Func<Stream>)(() => assembly.GetManifestResourceStream(name)!)));

    private static string Extract(
        IEnumerable<(string Name, Func<Stream> Open)> resources, string destinationFolder,
        string area, string requiredFile, string missing)
    {
        var matches = resources.Where(resource => IsIn(resource.Name, area)).ToArray();
        if (!matches.Any(resource =>
                Relative(resource.Name, area).EndsWith(requiredFile, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(missing);
        }

        var root = Path.GetFullPath(destinationFolder);
        Directory.CreateDirectory(root);
        foreach (var (name, open) in matches)
        {
            var path = Path.GetFullPath(Path.Combine(root, Relative(name, area)));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !path.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            using var source = open();
            using var target = File.Create(path);
            source.CopyTo(target);
        }

        return root;
    }

    private static bool IsIn(string name, string area) =>
        name.StartsWith(area + "/", StringComparison.Ordinal)
        || name.StartsWith(area + "\\", StringComparison.Ordinal);

    private static string Relative(string name, string area)
    {
        var rest = name[area.Length..].TrimStart('/', '\\');
        return rest.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
    }
}

/// <summary>
/// The desktop log. Every line goes through the masker the caller supplies.
/// The file is capped and rotated; a few older files are kept.
/// </summary>
public sealed class DesktopLog
{
    public const int FilesToKeep = 3;
    public const long DefaultCapBytes = 256 * 1024;

    private readonly object _gate = new();
    private Func<string, string> _mask = static text => text;
    private string? _path;
    private long _cap = DefaultCapBytes;

    public void Start(string logFolder, Func<string, string> mask, long capBytes = DefaultCapBytes)
    {
        Directory.CreateDirectory(logFolder);
        _path = Path.Combine(logFolder, "desktop.log");
        _mask = mask;
        _cap = capBytes < 1 ? 1 : capBytes;
    }

    public void Info(string message) => Write("INFO ", message, null);

    public void Error(string message) => Write("ERROR", message, null);

    public void Error(string message, Exception exception) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? exception)
    {
        lock (_gate)
        {
            if (_path is null)
            {
                return;
            }

            var text = exception is null ? message : message + " " + Chain(exception);
            string masked;
            try
            {
                masked = _mask(text);
            }
            catch (Exception)
            {
                masked = "[log line withheld: masking failed]";
            }

            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {masked}{Environment.NewLine}";
            try
            {
                var incoming = Encoding.UTF8.GetByteCount(line);
                if (File.Exists(_path) && new FileInfo(_path).Length + incoming > _cap)
                {
                    Rotate();
                }

                File.AppendAllText(_path, line);
            }
            catch (IOException)
            {
                // A locked or full disk is not worth a second failure while the app is starting.
            }
        }
    }

    private static string Chain(Exception exception)
    {
        var parts = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            parts.Add(current.GetType().Name + ": " + current.Message);
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    if (!ReferenceEquals(inner, current.InnerException))
                    {
                        parts.Add(Chain(inner));
                    }
                }
            }
        }

        return string.Join(" ", parts);
    }

    private void Rotate()
    {
        var folder = Path.GetDirectoryName(_path)!;
        var oldest = Archived(folder, FilesToKeep);
        if (File.Exists(oldest))
        {
            File.Delete(oldest);
        }

        for (var index = FilesToKeep - 1; index >= 1; index--)
        {
            var source = Archived(folder, index);
            if (File.Exists(source))
            {
                File.Move(source, Archived(folder, index + 1), overwrite: true);
            }
        }

        File.Move(_path!, Archived(folder, 1), overwrite: true);
    }

    private static string Archived(string folder, int index) =>
        Path.Combine(folder, $"desktop.{index}.log");
}

/// <summary>The one crash dialog. Callers wire the process events.</summary>
public static class CrashReport
{
    public const string DialogText = "TrueBalance hit a problem. Your books file was not changed by this message. Details are in the log in your TrueBalance folder.";

    public static void Report(Exception? exception, Action<string> showDialog, Action<string, Exception?> logLine)
    {
        logLine(exception is null ? DialogText : exception.Message, exception);
        showDialog(DialogText);
    }
}
