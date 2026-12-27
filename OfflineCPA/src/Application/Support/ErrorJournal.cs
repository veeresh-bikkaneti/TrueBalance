using System.Diagnostics;

namespace Application.Support;

/// <summary>
/// One remembered error, built from the exception object and nothing else: when, which
/// exception types, and which method and line. No message, data or file path is ever read,
/// so there is no free text for a name or an amount to hide in.
/// </summary>
public sealed record ErrorLine(DateTime AtUtc, string ExceptionType, string Location);

/// <summary>The last few errors since the app started. Memory only: closing the app forgets them.</summary>
public sealed class ErrorJournal
{
    public const int Capacity = 10;

    private static readonly HashSet<string> OwnAssemblies =
        ["Application", "Backend", "Domain", "Infrastructure", "TrueBalance"];

    private readonly Queue<ErrorLine> _lines = new();

    public void Record(Exception exception, DateTime atUtc)
    {
        var inner = exception.GetBaseException();
        var type = exception.GetType().FullName ?? "unknown";
        if (!ReferenceEquals(inner, exception))
        {
            type += " <- " + (inner.GetType().FullName ?? "unknown");
        }

        // An inner exception that was never thrown has no frames; use the outer one then.
        var line = new ErrorLine(atUtc, type, Locate(inner.StackTrace is null ? exception : inner));
        lock (_lines)
        {
            _lines.Enqueue(line);
            if (_lines.Count > Capacity)
            {
                _lines.Dequeue();
            }
        }
    }

    public IReadOnlyList<ErrorLine> Recent()
    {
        lock (_lines)
        {
            return _lines.ToArray();
        }
    }

    /// <summary>The first frame in our own code, else the throwing frame. Never the source file path.</summary>
    private static string Locate(Exception exception)
    {
        var frames = new StackTrace(exception, fNeedFileInfo: true).GetFrames();
        var frame = frames.FirstOrDefault(f =>
                OwnAssemblies.Contains(f.GetMethod()?.DeclaringType?.Assembly.GetName().Name ?? ""))
            ?? frames.FirstOrDefault();
        var method = frame?.GetMethod();
        if (frame is null || method is null)
        {
            return "location unavailable";
        }

        var number = frame.GetFileLineNumber();
        var at = number > 0 ? $" line {number}" : "";
        return $"{method.DeclaringType?.FullName}.{method.Name}{at}";
    }
}
