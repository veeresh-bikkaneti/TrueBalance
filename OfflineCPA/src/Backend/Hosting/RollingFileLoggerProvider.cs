using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Backend.Hosting;

/// <summary>
/// The Desktop mode's only log sink: one rolling text file per day in the
/// data folder's logs directory, at Warning and above, with files older than
/// the retention span removed. It sits behind the same PII redaction provider
/// as the console sink, so no raw PII reaches the disk. Daily files are how
/// this slice reads "one rolling text file ... kept for 7 days" [Inferred].
/// </summary>
public sealed class RollingFileLoggerProvider : ILoggerProvider
{
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromDays(7);
    private const string FilePrefix = "truebalance-";
    private const string FileExtension = ".log";

    private readonly string _folder;
    private readonly TimeSpan _retention;
    private readonly LogLevel _minimumLevel;
    private readonly object _gate = new();
    private string _currentFile = "";
    private DateTime _currentDate;

    public RollingFileLoggerProvider(string folder, TimeSpan? retention = null, LogLevel minimumLevel = LogLevel.Warning)
    {
        _folder = folder;
        _retention = retention ?? DefaultRetention;
        _minimumLevel = minimumLevel;
        Directory.CreateDirectory(folder);
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
        // Nothing held open: every line is written and closed.
    }

    private void WriteLine(string line)
    {
        lock (_gate)
        {
            var today = DateTime.Today;
            if (_currentFile.Length == 0 || _currentDate != today)
            {
                _currentDate = today;
                _currentFile = Path.Combine(_folder, $"{FilePrefix}{today:yyyyMMdd}{FileExtension}");
                Cleanup();
            }

            File.AppendAllText(_currentFile, line + Environment.NewLine);
        }
    }

    private void Cleanup()
    {
        foreach (var file in Directory.EnumerateFiles(_folder, $"{FilePrefix}*{FileExtension}"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length <= FilePrefix.Length)
            {
                continue;
            }

            if (DateTime.TryParseExact(
                    name.AsSpan(FilePrefix.Length),
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var date)
                && date < DateTime.Today - _retention)
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                    // A locked old file is removed on a later day.
                }
            }
        }
    }

    private sealed class FileLogger : ILogger
    {
        private readonly RollingFileLoggerProvider _owner;
        private readonly string _category;

        public FileLogger(RollingFileLoggerProvider owner, string category)
        {
            _owner = owner;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= _owner._minimumLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var builder = new StringBuilder();
            builder.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
                .Append(' ').Append(logLevel).Append(' ').Append(_category).Append(": ")
                .Append(formatter(state, exception));
            if (exception is not null)
            {
                builder.AppendLine();
                builder.Append(exception.GetType().FullName).Append(": ").Append(exception.Message);
            }

            _owner.WriteLine(builder.ToString());
        }
    }
}
