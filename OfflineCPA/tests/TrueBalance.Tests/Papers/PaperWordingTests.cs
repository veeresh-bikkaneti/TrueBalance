using Application.Papers;
using Application.Papers.Ports;
using Infrastructure.Papers.Kinds;

namespace TrueBalance.Tests.Papers;

/// <summary>Q2 and the duplicate-drop date: the words say where rows go, and the day is the local one.</summary>
public sealed class PaperWordingTests
{
    [Fact]
    public void The_statement_button_says_the_rows_go_to_sort_and_post()
        => Assert.Equal("Add 9 entries to Sort and post", ((IPaperKind)new StatementKind()).AddLabel(9));

    [Fact]
    public void The_first_drop_date_is_shown_as_the_local_day_not_the_utc_day()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("minus8", TimeSpan.FromHours(-8), "minus8", "minus8");
        var stored = new DateTime(2026, 1, 6, 2, 30, 0, DateTimeKind.Unspecified);

        Assert.Equal("2026-01-05", PaperAddChecks.LocalDay(stored, zone));
    }
}
