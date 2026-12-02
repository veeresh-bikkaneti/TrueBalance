using Application.Interfaces;
using Application.Uploads;

namespace Infrastructure.Throttle;

/// <summary>
/// In-memory slowdown. The 4th try after three wrong answers waits 1 second,
/// then each later wrong answer doubles the wait, up to 5 minutes.
/// While a wait is still running, the route must not check the secret.
/// </summary>
public sealed class WrongTryThrottle(IClock clock) : IWrongTryThrottle
{
    private const int FreeTries = 3;
    private const int MaxSeconds = 300;

    private readonly object _gate = new();
    private readonly Counter _passphrase = new();
    private readonly Counter _recovery = new();

    public int? PassphraseWaitSeconds()
    {
        lock (_gate)
        {
            return _passphrase.WaitSeconds(clock.UtcNow);
        }
    }

    public int? RecoveryWaitSeconds()
    {
        lock (_gate)
        {
            return _recovery.WaitSeconds(clock.UtcNow);
        }
    }

    public void PassphraseFailed()
    {
        lock (_gate)
        {
            _passphrase.Failed(clock.UtcNow);
        }
    }

    public void PassphraseSucceeded()
    {
        lock (_gate)
        {
            _passphrase.Reset();
        }
    }

    public void RecoveryFailed()
    {
        lock (_gate)
        {
            _recovery.Failed(clock.UtcNow);
        }
    }

    public void RecoverySucceeded()
    {
        lock (_gate)
        {
            _recovery.Reset();
        }
    }

    private sealed class Counter
    {
        private int _failures;
        private DateTime _blockedUntil;

        public int? WaitSeconds(DateTime now)
        {
            if (now >= _blockedUntil)
            {
                return null;
            }

            var seconds = (int)Math.Ceiling((_blockedUntil - now).TotalSeconds);
            return Math.Max(seconds, 1);
        }

        public void Failed(DateTime now)
        {
            _failures++;
            if (_failures < FreeTries)
            {
                return;
            }

            var shift = _failures - FreeTries;
            var seconds = shift >= 9 ? MaxSeconds : Math.Min(1 << shift, MaxSeconds);
            _blockedUntil = now.AddSeconds(seconds);
        }

        public void Reset()
        {
            _failures = 0;
            _blockedUntil = default;
        }
    }
}
