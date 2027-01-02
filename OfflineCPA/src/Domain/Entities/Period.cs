using Domain.Ledger;

namespace Domain.Entities;

/// <summary>An accounting period. Once locked, nothing may be posted into it.</summary>
public class Period
{
    private readonly List<IDomainEvent> _events = new();

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public bool IsLocked { get; private set; }

    /// <summary>When the period was locked, from the app's clock. Null for periods locked before this was recorded: "Lock time not recorded".</summary>
    public DateTime? LockedAtUtc { get; private set; }
    public IReadOnlyList<IDomainEvent> DomainEvents => _events;

    /// <summary>Copies raised events and clears them so a dispatcher writes each one once.</summary>
    public IReadOnlyList<IDomainEvent> PullEvents()
    {
        var copy = _events.ToArray();
        _events.Clear();
        return copy;
    }

    private Period() { }

    /// <summary>Creates an open period. Invariants: name is required and EndDate is not before StartDate.</summary>
    /// <exception cref="LedgerRuleException">Invariant violated.</exception>
    public static Period Create(string name, DateOnly startDate, DateOnly endDate)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new LedgerRuleException("A period requires a name.");
        if (endDate < startDate)
            throw new LedgerRuleException($"Period end date {endDate:yyyy-MM-dd} is before start date {startDate:yyyy-MM-dd}.");
        return new Period { Name = name.Trim(), StartDate = startDate, EndDate = endDate };
    }

    /// <summary>
    /// The open calendar month that covers the date. The id comes from the year and month, so two
    /// writers that create the same month collide on the key instead of storing it twice.
    /// </summary>
    public static Period ForMonth(DateOnly date)
    {
        var start = new DateOnly(date.Year, date.Month, 1);
        var period = Create(
            start.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture),
            start,
            start.AddMonths(1).AddDays(-1));
        period.Id = new Guid(date.Year, (short)date.Month, 0, 0x54, 0x42, 0x2d, 0x6d, 0x6f, 0x6e, 0x74, 0x68);
        return period;
    }

    /// <summary>True when the date falls within the period, bounds inclusive.</summary>
    public bool Contains(DateOnly date) => date >= StartDate && date <= EndDate;

    /// <summary>Locks the period and records when. Locking again throws. Reopen is a separate step.</summary>
    /// <exception cref="LedgerRuleException">The period is already locked.</exception>
    public void Lock(DateTime lockedAtUtc)
    {
        if (IsLocked)
            throw new LedgerRuleException($"Period '{Name}' is already locked.");
        IsLocked = true;
        LockedAtUtc = lockedAtUtc;
        _events.Add(new PeriodLocked(Id));
    }

    /// <summary>Opens a locked period again. Posted entries are left as they are.</summary>
    /// <exception cref="LedgerRuleException">The period is not locked.</exception>
    public void Reopen(string reason = "")
    {
        if (!IsLocked)
            throw new LedgerRuleException($"Period '{Name}' is not locked.");
        IsLocked = false;
        LockedAtUtc = null;
        _events.Add(new PeriodReopened(Id, reason));
    }
}
