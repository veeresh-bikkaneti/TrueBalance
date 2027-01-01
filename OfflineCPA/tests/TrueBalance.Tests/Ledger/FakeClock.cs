using Application.Interfaces;

namespace TrueBalance.Tests.Ledger;

/// <summary>Deterministic clock. Every read returns the current value; tests advance it explicitly.</summary>
public sealed class FakeClock : IClock
{
    /// <param name="start">The UTC instant. Defaults to a fixed noon UTC.</param>
    /// <param name="zone">The user's time zone for Today and LocalNow. Defaults to UTC.</param>
    public FakeClock(DateTime? start = null, TimeZoneInfo? zone = null)
    {
        UtcNow = start ?? new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
        Zone = zone ?? TimeZoneInfo.Utc;
    }

    public DateTime UtcNow { get; private set; }

    public TimeZoneInfo Zone { get; }

    public void Advance(TimeSpan by) => UtcNow += by;
}
