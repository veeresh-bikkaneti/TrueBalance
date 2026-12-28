namespace Domain.Ledger;

public sealed record EntryDrafted(Guid EntryId, Guid PeriodId, DateTime OccurredAtUtc) : IDomainEvent;

public sealed record EntryPosted(Guid EntryId, Guid PeriodId, DateTime OccurredAtUtc) : IDomainEvent;

public sealed record EntryReversed(Guid ReversalEntryId, Guid OriginalEntryId, Guid PeriodId, DateTime OccurredAtUtc) : IDomainEvent;

public sealed record PeriodLocked(Guid PeriodId) : IDomainEvent;

public sealed record PeriodReopened(Guid PeriodId, string Reason = "") : IDomainEvent;
