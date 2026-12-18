namespace TrueBalance.Desktop;

/// <summary>
/// One instance of the app per login session. The first start holds the gate; a second
/// start cannot take it and instead asks the first window to come forward through the
/// named event.
/// </summary>
public sealed class SingleInstanceGate : IDisposable
{
    public const string MutexName = @"Local\TrueBalance.App.SingleInstance";
    public const string BringToFrontEventName = @"Local\TrueBalance.App.BringToFront";

    // The running instance opens the event before its slow startup, but the very first
    // moment of a launch can still be too early, so the asking side keeps trying for a
    // short while and then gives up quietly.
    private const int SignalWindowMilliseconds = 3000;
    private const int SignalRetryMilliseconds = 100;

    private readonly string _mutexName;
    private readonly string _bringToFrontEventName;
    private Mutex? _mutex;

    /// <summary>The production names, shared by every start of the app.</summary>
    public SingleInstanceGate()
        : this(MutexName, BringToFrontEventName)
    {
    }

    /// <summary>Tests inject their own names, so they never touch a real instance's
    /// gate and never wait behind each other on the one shared name.</summary>
    public SingleInstanceGate(string mutexName, string bringToFrontEventName)
    {
        _mutexName = mutexName;
        _bringToFrontEventName = bringToFrontEventName;
    }

    /// <summary>True when this process is the only one; false when another one is already running.</summary>
    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: false, _mutexName);
        try
        {
            return _mutex.WaitOne(TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            return true; // the previous instance died without letting go
        }
    }

    /// <summary>
    /// Asks the running window to come forward. It retries for a short while, so a launch
    /// that lands while the other instance is still starting is not lost. Safe to call when
    /// nothing ever listens.
    /// </summary>
    public void SignalExisting()
    {
        var giveUpAt = Environment.TickCount64 + SignalWindowMilliseconds;
        while (true)
        {
            if (TrySignal())
            {
                return;
            }

            if (Environment.TickCount64 >= giveUpAt)
            {
                return; // nothing picked it up; there is no window to raise
            }

            Thread.Sleep(SignalRetryMilliseconds);
        }
    }

    /// <summary>True when the running instance took the signal.</summary>
    private bool TrySignal()
    {
        try
        {
            using var bringToFront = EventWaitHandle.OpenExisting(_bringToFrontEventName);
            bringToFront.Set();
            return true;
        }
        catch (Exception ex) when (
            ex is WaitHandleCannotBeOpenedException
                or IOException
                or UnauthorizedAccessException)
        {
            return false; // no window is listening yet (it is still starting)
        }
    }

    /// <summary>The handle the running instance listens on so it can be brought forward.</summary>
    public EventWaitHandle ListenForBringToFront() =>
        new(initialState: false, EventResetMode.AutoReset, _bringToFrontEventName);

    public void Dispose()
    {
        if (_mutex is null)
        {
            return;
        }

        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // This process never owned the gate; there is nothing to release.
        }

        _mutex.Dispose();
    }
}
