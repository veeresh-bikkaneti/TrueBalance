using System.Globalization;

namespace Domain.Entities;

public enum RecurringFrequency
{
    Weekly = 0,
    Monthly = 1,
    Yearly = 2
}

/// <summary>Ordered suggestion rule for categorizing imported or repeating entries. Never posts on its own.</summary>
public class CategoryRule
{
    public const int MaxPayeeLength = 300;

    public Guid Id { get; set; } = Guid.NewGuid();
    public int SortOrder { get; set; }
    public string PayeeContains { get; set; } = string.Empty;
    public bool MoneyIn { get; set; }
    public Guid CategoryAccountId { get; set; }
    public Guid MoneyAccountId { get; set; }
    public bool Learned { get; set; }
    public DateTime CreatedUtc { get; set; }
}

/// <summary>A repeating bill, subscription, or income schedule. Due dates come from AnchorDate, never previous dates.</summary>
public class RecurringEntry
{
    public const int MaxPayeeLength = 300;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Payee { get; set; } = string.Empty;
    public bool MoneyIn { get; set; }
    public decimal Amount { get; set; }
    public Guid CategoryAccountId { get; set; }
    public Guid MoneyAccountId { get; set; }
    public RecurringFrequency Frequency { get; set; }
    public DateOnly AnchorDate { get; set; }
    public bool Stopped { get; set; }
    public DateTime CreatedUtc { get; set; }

    /// <summary>Computes the n-th due date (0-based) directly from AnchorDate, clamping month-end and Feb 29.</summary>
    public DateOnly DueDateAt(int index)
    {
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
        return Frequency switch
        {
            RecurringFrequency.Weekly => AnchorDate.AddDays(7 * index),
            RecurringFrequency.Monthly => AnchorDate.AddMonths(index),
            RecurringFrequency.Yearly => AnchorDate.AddYears(index),
            _ => throw new ArgumentOutOfRangeException(nameof(Frequency))
        };
    }

    public string PeriodKeyFor(DateOnly dueDate) => PeriodKeyFor(Frequency, dueDate);

    /// <summary>Period key derived strictly from the scheduled due date, never the user-edited posting date.</summary>
    public static string PeriodKeyFor(RecurringFrequency frequency, DateOnly dueDate)
    {
        if (frequency == RecurringFrequency.Weekly)
        {
            var dt = dueDate.ToDateTime(TimeOnly.MinValue);
            return $"{ISOWeek.GetYear(dt):D4}-W{ISOWeek.GetWeekOfYear(dt):D2}";
        }
        return frequency switch
        {
            RecurringFrequency.Monthly => $"{dueDate.Year:D4}-{dueDate.Month:D2}",
            RecurringFrequency.Yearly => $"{dueDate.Year:D4}",
            _ => throw new ArgumentOutOfRangeException(nameof(frequency))
        };
    }

    /// <summary>First due date from AnchorDate whose period has no recorded occurrence.</summary>
    public DateOnly NextDate(IReadOnlySet<string> takenPeriodKeys)
    {
        for (var n = 0; n < 10_000; n++)
        {
            var candidate = DueDateAt(n);
            if (!takenPeriodKeys.Contains(PeriodKeyFor(candidate)))
                return candidate;
        }
        return DueDateAt(0);
    }

    /// <summary>All due periods from AnchorDate through today that have no recorded occurrence, oldest first.</summary>
    public IReadOnlyList<(string PeriodKey, DateOnly DueDate)> DueOccurrencesThrough(DateOnly today, IReadOnlySet<string> takenPeriodKeys)
    {
        if (Stopped) return [];
        var list = new List<(string PeriodKey, DateOnly DueDate)>();
        for (var n = 0; n < 10_000; n++)
        {
            var due = DueDateAt(n);
            if (due > today) break;
            var key = PeriodKeyFor(due);
            if (!takenPeriodKeys.Contains(key))
                list.Add((key, due));
        }
        return list;
    }

    /// <summary>Finds the scheduled due date matching a period key from AnchorDate, falling back if re-anchored.</summary>
    public DateOnly DueDateForPeriodKey(string periodKey, DateOnly fallbackDate)
    {
        var limit = fallbackDate.AddYears(2);
        for (var n = 0; n < 2_000; n++)
        {
            var due = DueDateAt(n);
            if (PeriodKeyFor(due) == periodKey) return due;
            if (n > 100 && due > limit) break;
        }
        return fallbackDate;
    }
}

/// <summary>One settled or skipped period of a recurring entry. Unique on (RecurringEntryId, PeriodKey).</summary>
public class RecurringOccurrence
{
    public const string StatePosted = "posted";
    public const string StateLinked = "linked";
    public const string StateSkipped = "skipped";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RecurringEntryId { get; set; }
    public string PeriodKey { get; set; } = string.Empty;
    public DateOnly DueDate { get; set; }
    public string State { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; }
}
