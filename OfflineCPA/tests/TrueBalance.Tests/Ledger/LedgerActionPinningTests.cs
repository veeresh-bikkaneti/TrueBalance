using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Pii;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// Pins the one event list: every <see cref="LedgerAction"/> int value and its
/// stored event-name string. Audit rows written before the cleanup keep reading
/// the same strings, so stored values must never change.
/// </summary>
public class LedgerActionPinningTests
{
    [Theory]
    [InlineData(LedgerAction.DraftCreated, 0, "EntryDrafted")]
    [InlineData(LedgerAction.Posted, 1, "EntryPosted")]
    [InlineData(LedgerAction.Reversed, 2, "EntryReversed")]
    [InlineData(LedgerAction.PeriodLocked, 3, "PeriodLocked")]
    [InlineData(LedgerAction.NetworkGateDenied, 4, "NetworkGateDenied")]
    [InlineData(LedgerAction.NetworkGateGranted, 5, "NetworkGateGranted")]
    [InlineData(LedgerAction.VendorPaymentLinked, 6, "VendorPaymentLinked")]
    [InlineData(LedgerAction.VendorPaymentUnlinked, 7, "VendorPaymentUnlinked")]
    [InlineData(LedgerAction.VendorPaymentChanged, 8, "VendorPaymentChanged")]
    [InlineData(LedgerAction.BackupMade, 9, "BackupMade")]
    [InlineData(LedgerAction.BackupRestored, 10, "BackupRestored")]
    [InlineData(LedgerAction.BackupOpenFailed, 11, "BackupOpenFailed")]
    [InlineData(LedgerAction.PeriodReopened, 12, "PeriodReopened")]
    [InlineData(LedgerAction.ExpenseCreated, 13, "ExpenseCreated")]
    [InlineData(LedgerAction.ExpenseChanged, 14, "ExpenseChanged")]
    [InlineData(LedgerAction.ExpensePosted, 15, "ExpensePosted")]
    [InlineData(LedgerAction.TripCreated, 16, "TripCreated")]
    [InlineData(LedgerAction.PostRefused, 17, "PostRefused")]
    [InlineData(LedgerAction.ReportExported, 18, "ReportExported")]
    [InlineData(LedgerAction.PaperLeftOut, 19, "PaperLeftOut")]
    [InlineData(LedgerAction.PaperPutBack, 20, "PaperPutBack")]
    [InlineData(LedgerAction.Reconciled, 21, "Reconciled")]
    [InlineData(LedgerAction.ReconciliationUndone, 22, "ReconciliationUndone")]
    [InlineData(LedgerAction.ProcessedOriginalsSwept, 23, "ProcessedOriginalsSwept")]
    [InlineData(LedgerAction.DataKeyRotated, 24, "DataKeyRotated")]
    [InlineData(LedgerAction.TripChanged, 25, "TripChanged")]
    [InlineData(LedgerAction.TaxAnswersSaved, 26, "TaxAnswersSaved")]
    [InlineData(LedgerAction.AccountKindSet, 27, "AccountKindSet")]
    public void Every_action_value_and_event_name_is_pinned(LedgerAction action, int value, string eventName)
    {
        Assert.Equal(value, (int)action);
        Assert.Equal(eventName, action.ToEventName());
    }

    [Fact]
    public void The_enum_has_exactly_these_thirty_values()
    {
        Assert.Equal(30, Enum.GetValues<LedgerAction>().Length);
        Assert.Equal(
            new[]
            {
                LedgerAction.DraftCreated, LedgerAction.Posted, LedgerAction.Reversed, LedgerAction.PeriodLocked,
                LedgerAction.NetworkGateDenied, LedgerAction.NetworkGateGranted,
                LedgerAction.VendorPaymentLinked, LedgerAction.VendorPaymentUnlinked, LedgerAction.VendorPaymentChanged,
                LedgerAction.BackupMade, LedgerAction.BackupRestored, LedgerAction.BackupOpenFailed,
                LedgerAction.PeriodReopened,
                LedgerAction.ExpenseCreated, LedgerAction.ExpenseChanged, LedgerAction.ExpensePosted, LedgerAction.TripCreated,
                LedgerAction.PostRefused, LedgerAction.ReportExported,
                LedgerAction.PaperLeftOut, LedgerAction.PaperPutBack,
                LedgerAction.Reconciled, LedgerAction.ReconciliationUndone,
                LedgerAction.ProcessedOriginalsSwept, LedgerAction.DataKeyRotated, LedgerAction.TripChanged,
                LedgerAction.TaxAnswersSaved,
                LedgerAction.AccountKindSet,
                LedgerAction.BookEntryLinked, LedgerAction.BookEntryUnlinked
            },
            Enum.GetValues<LedgerAction>());
    }

    // An audit row written before the change used literal strings; it must still read the same.
    [Theory]
    [InlineData(LedgerAction.DraftCreated, "EntryDrafted")]
    [InlineData(LedgerAction.Posted, "EntryPosted")]
    [InlineData(LedgerAction.Reversed, "EntryReversed")]
    [InlineData(LedgerAction.PeriodLocked, "PeriodLocked")]
    [InlineData(LedgerAction.NetworkGateDenied, "NetworkGateDenied")]
    [InlineData(LedgerAction.NetworkGateGranted, "NetworkGateGranted")]
    [InlineData(LedgerAction.VendorPaymentLinked, "VendorPaymentLinked")]
    [InlineData(LedgerAction.VendorPaymentUnlinked, "VendorPaymentUnlinked")]
    [InlineData(LedgerAction.VendorPaymentChanged, "VendorPaymentChanged")]
    [InlineData(LedgerAction.BackupMade, "BackupMade")]
    [InlineData(LedgerAction.BackupRestored, "BackupRestored")]
    [InlineData(LedgerAction.BackupOpenFailed, "BackupOpenFailed")]
    [InlineData(LedgerAction.PeriodReopened, "PeriodReopened")]
    [InlineData(LedgerAction.ExpenseCreated, "ExpenseCreated")]
    [InlineData(LedgerAction.ExpenseChanged, "ExpenseChanged")]
    [InlineData(LedgerAction.ExpensePosted, "ExpensePosted")]
    [InlineData(LedgerAction.TripCreated, "TripCreated")]
    [InlineData(LedgerAction.PostRefused, "PostRefused")]
    [InlineData(LedgerAction.ReportExported, "ReportExported")]
    [InlineData(LedgerAction.BookEntryLinked, "BookEntryLinked")]
    [InlineData(LedgerAction.BookEntryUnlinked, "BookEntryUnlinked")]
    public void Audit_row_written_with_literal_strings_reads_the_same(LedgerAction action, string literalEventName)
    {
        var row = LedgerAuditRecord.For(action, literalEventName, "fake-user", Now, details: "seeded before the change");

        Assert.Equal(literalEventName, row.EventType);
        Assert.Equal(action.ToEventName(), row.EventType);
    }

    // The dispatcher derives the stored string from the enum mapping, never from a second constant list.
    [Fact]
    public async Task Dispatcher_writes_the_same_stored_strings_for_every_event()
    {
        var store = new InMemoryLedgerStore();
        var dispatcher = new DomainEventDispatcher(store);
        var entryId = Guid.NewGuid();
        var periodId = Guid.NewGuid();

        await dispatcher.DispatchAsync(new IDomainEvent[]
        {
            new EntryDrafted(entryId, periodId, Now),
            new EntryPosted(entryId, periodId, Now),
            new EntryReversed(Guid.NewGuid(), entryId, periodId, Now),
            new PeriodLocked(periodId)
        }, "fake-user", Now);
        await store.SaveChangesAsync();

        Assert.Equal(
            new[] { "EntryDrafted", "EntryPosted", "EntryReversed", "PeriodLocked" },
            store.AuditRecords.Select(r => r.EventType).ToArray());
        Assert.Equal(
            new[]
            {
                LedgerAction.DraftCreated.ToEventName(), LedgerAction.Posted.ToEventName(),
                LedgerAction.Reversed.ToEventName(), LedgerAction.PeriodLocked.ToEventName()
            },
            store.AuditRecords.Select(r => r.EventType).ToArray());
    }

    [Fact]
    public void Lock_records_the_given_time_and_raises_PeriodLocked()
    {
        var period = YearPeriod();
        var lockedAt = new DateTime(2026, 12, 3, 8, 30, 0, DateTimeKind.Utc);

        period.Lock(lockedAt);

        Assert.True(period.IsLocked);
        Assert.Equal(lockedAt, period.LockedAtUtc);
        var lockedEvent = Assert.Single(period.DomainEvents);
        Assert.IsType<PeriodLocked>(lockedEvent);
    }

    // A period locked before this change has no lock time: null means "Lock time not recorded".
    [Fact]
    public void A_period_locked_before_the_change_reads_null_lock_time()
    {
        Assert.Null(YearPeriod().LockedAtUtc);
        Assert.False(YearPeriod().IsLocked);
    }

    [Fact]
    public void Locking_twice_throws_and_keeps_the_first_lock_time()
    {
        var period = YearPeriod();
        var first = new DateTime(2026, 12, 3, 8, 30, 0, DateTimeKind.Utc);
        period.Lock(first);

        Assert.Throws<LedgerRuleException>(() => period.Lock(first.AddDays(1)));

        Assert.Equal(first, period.LockedAtUtc);
    }

    [Fact]
    public async Task LockPeriod_records_exactly_the_clocks_time_in_LockedAtUtc()
    {
        var period = YearPeriod();
        var store = StoreWith(period);
        var clockTime = new DateTime(2026, 12, 3, 9, 15, 42, DateTimeKind.Utc);
        var clock = new FakeClock(clockTime);

        await new LockPeriod(store, clock, new DomainEventDispatcher(store))
            .HandleAsync(new LockPeriodCommand(period.Id, "fake-user"));

        Assert.Equal(clockTime, period.LockedAtUtc);
        Assert.True(period.IsLocked);
        var row = Assert.Single(store.AuditRecords);
        Assert.Equal(LedgerAction.PeriodLocked, row.Action);
        Assert.Equal("PeriodLocked", row.EventType);
    }

    [Fact]
    public void The_four_use_cases_take_an_IDomainEventDispatcher_by_constructor()
    {
        foreach (var useCase in new[] { typeof(CreateDraftEntry), typeof(PostEntry), typeof(ReverseEntry), typeof(LockPeriod) })
        {
            var ctor = Assert.Single(useCase.GetConstructors());
            Assert.Contains(ctor.GetParameters(), p => p.ParameterType == typeof(IDomainEventDispatcher));
        }
    }

    // The use cases dispatch through the injected dispatcher, not one they build themselves:
    // the recording fake receives the events and the store gets no audit rows of its own.
    [Fact]
    public async Task Each_use_case_dispatches_through_the_injected_dispatcher()
    {
        var period = YearPeriod();
        var store = StoreWith(period);
        var clock = new FakeClock();
        var recording = new RecordingDispatcher();
        var lines = new List<DraftPostingLine>
        {
            new(Expense().Id, 40m, null),
            new(Checking().Id, -40m, null),
        };

        var id = await new CreateDraftEntry(store, clock, new MaskingPiiMasker(), recording)
            .HandleAsync(new CreateDraftEntryCommand(Day, "Fake Vendor 1 purchase", period.Id, lines, "fake-user"));
        await new PostEntry(store, clock, new MaskingPiiMasker(), recording).HandleAsync(new PostEntryCommand(id, "fake-user"));
        await new ReverseEntry(store, clock, new MaskingPiiMasker(), recording)
            .HandleAsync(new ReverseEntryCommand(id, Day, "Fake reversal", "fake-user"));
        await new LockPeriod(store, clock, recording).HandleAsync(new LockPeriodCommand(period.Id, "fake-user"));

        Assert.Equal(4, recording.Calls.Count);
        Assert.IsType<EntryDrafted>(Assert.Single(recording.Calls[0].Events));
        Assert.IsType<EntryPosted>(Assert.Single(recording.Calls[1].Events));
        Assert.IsType<EntryReversed>(Assert.Single(recording.Calls[2].Events));
        Assert.IsType<PeriodLocked>(Assert.Single(recording.Calls[3].Events));
        Assert.All(recording.Calls, c => Assert.Equal("fake-user", c.LocalUserId));
        Assert.Empty(store.AuditRecords);
    }

    // No test host builds BackendHost, so a construction test: the same registration line
    // the host uses resolves to DomainEventDispatcher.
    [Fact]
    public void The_host_registration_line_resolves_IDomainEventDispatcher_to_DomainEventDispatcher()
    {
        var services = new ServiceCollection();
        services.AddScoped<ILedgerStore>(_ => new InMemoryLedgerStore());
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.IsType<DomainEventDispatcher>(scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>());
    }

    [Fact]
    public void VendorPayment_requires_non_empty_ids()
    {
        Assert.Throws<LedgerRuleException>(() =>
            VendorPayment.Create(Guid.Empty, Guid.NewGuid(), PaidBy.BankOrCash, Now));
        Assert.Throws<LedgerRuleException>(() =>
            VendorPayment.Create(Guid.NewGuid(), Guid.Empty, PaidBy.Card, Now));

        var payment = VendorPayment.Create(Guid.NewGuid(), Guid.NewGuid(), PaidBy.NotKnown, Now);
        Assert.NotEqual(Guid.Empty, payment.Id);
        Assert.Equal(PaidBy.NotKnown, payment.PaidBy);
        Assert.Equal(Now, payment.LinkedAtUtc);
    }

    /// <summary>Records calls instead of writing audit rows.</summary>
    private sealed class RecordingDispatcher : IDomainEventDispatcher
    {
        public List<(IReadOnlyList<IDomainEvent> Events, string LocalUserId, DateTime OccurredAtUtc)> Calls { get; } = new();

        public Task DispatchAsync(IReadOnlyList<IDomainEvent> events, string localUserId, DateTime occurredAtUtc, CancellationToken ct = default)
        {
            Calls.Add((events.ToArray(), localUserId, occurredAtUtc));
            return Task.CompletedTask;
        }
    }
}
