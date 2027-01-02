namespace Application.Interfaces;

public interface IClock
{
    DateTime UtcNow { get; }

    /// <summary>The user's time zone. The machine's zone unless a test picks another.</summary>
    TimeZoneInfo Zone => TimeZoneInfo.Local;

    /// <summary>Wall-clock now in <see cref="Zone"/>. "Today" and default years come from here, never from UtcNow.</summary>
    DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, Zone);

    /// <summary>Today's calendar date in <see cref="Zone"/>.</summary>
    DateOnly Today => DateOnly.FromDateTime(LocalNow);
}
