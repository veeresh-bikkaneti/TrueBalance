using System.Globalization;
using System.Text;
using Application.Interfaces;
using Application.Papers;

namespace Application.Backups;

/// <summary>
/// Builds the calendar reminder file: one VCALENDAR with one all-day VEVENT that
/// repeats every N days (RFC 5545: CRLF line endings, lines folded at 75 octets,
/// a stable UID, DTSTART, RRULE and a display VALARM). It holds no business name,
/// no amount, no path and no link, and it is never sent anywhere.
/// [High 3/3: RFC 5545 sections 3.1 (CRLF, 75-octet folding), 3.6.1 (VEVENT requires
/// UID, DTSTAMP, DTSTART), 3.3.10 (RRULE FREQ/INTERVAL, repeats forever without
/// COUNT/UNTIL), 3.6.6 (VALARM ACTION:DISPLAY with TRIGGER and DESCRIPTION),
/// rfc-editor.org/rfc/rfc5545]
/// </summary>
public sealed class ReminderIcs(IBookSettingsStore settings, IClock clock)
{
    public const string StableUid = "truebalance-backup-reminder-v1@truebalance.local";
    public const string FileName = "truebalance-backup-reminder.ics";

    public async Task<byte[]> HandleAsync(CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct) ?? throw new BackupException("Set up your books first.");
        var days = book.BackupReminderDays;
        if (days <= 0)
        {
            throw new BackupException(BackupMessages.RemindersOff);
        }

        var now = clock.UtcNow;
        var today = clock.Today;
        var last = book.LastBackupAtUtc is { } at
            ? DateOnly.FromDateTime(PaperAddChecks.LocalTime(at, clock.Zone))
            : today;
        var nextDue = last.AddDays(days);
        if (nextDue <= today)
        {
            nextDue = today.AddDays(1);
        }

        var lines = new List<string>
        {
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//TrueBalance//Backup reminder//EN",
            "CALSCALE:GREGORIAN",
            "BEGIN:VEVENT",
            $"UID:{StableUid}",
            $"DTSTAMP:{now:yyyyMMddTHHmmss}Z",
            $"DTSTART;VALUE=DATE:{nextDue:yyyyMMdd}",
            $"RRULE:FREQ=DAILY;INTERVAL={days.ToString(CultureInfo.InvariantCulture)}",
            "SUMMARY:" + EscapeText("Back up TrueBalance"),
            "DESCRIPTION:" + EscapeText("Open TrueBalance, go to Settings, Backups, and make a backup."),
            "BEGIN:VALARM",
            "ACTION:DISPLAY",
            "TRIGGER:-P1D",
            "DESCRIPTION:" + EscapeText("Back up TrueBalance"),
            "END:VALARM",
            "END:VEVENT",
            "END:VCALENDAR",
        };

        var builder = new StringBuilder();
        foreach (var line in lines)
        {
            foreach (var folded in Fold(line))
            {
                builder.Append(folded).Append("\r\n");
            }
        }

        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    /// <summary>Escapes a TEXT value per RFC 5545 section 3.3.11: backslash, semicolon and comma.</summary>
    internal static string EscapeText(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal);

    /// <summary>Folds a content line at 75 octets with a CRLF plus one space, per RFC 5545 section 3.1. Content here is ASCII.</summary>
    internal static IEnumerable<string> Fold(string line)
    {
        const int limit = 75;
        if (Encoding.UTF8.GetByteCount(line) <= limit)
        {
            yield return line;
            yield break;
        }

        var first = true;
        while (line.Length > 0)
        {
            var take = Math.Min(line.Length, first ? limit : limit - 1);
            // Never split inside a UTF-8 multi-byte sequence (our lines are ASCII, but stay correct).
            while (take > 0 && Encoding.UTF8.GetByteCount(line[..take]) > (first ? limit : limit - 1))
            {
                take--;
            }

            yield return first ? line[..take] : " " + line[..take];
            line = line[take..];
            first = false;
        }
    }
}
