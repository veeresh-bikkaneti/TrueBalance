using Application.Charts;
using Application.Interfaces;
using Application.Ledger;
using Application.Reports;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Sqlite;
using TrueBalance.Tests.Vendors;

namespace TrueBalance.Tests.Ledger;

/// <summary>Reference field and reversal proof against the encrypted SQLite store, not an in-memory stand-in.</summary>
public sealed class JournalReferenceTests : SqliteStoreTestBase
{
    [Fact]
    public async Task Unbalanced_entry_is_refused_and_stays_a_draft()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var (period, expense, checking) = await SeedAsync(scope.Db);
        var (create, post, _, _, store) = Uses(scope.Db);

        var id = await create.HandleAsync(new CreateDraftEntryCommand(
            LedgerTestData.Day, "Fake Vendor 1 purchase", period.Id,
            new List<DraftPostingLine>
            {
                new(expense.Id, 10.50m, null),
                new(checking.Id, -10.25m, null),
            }, "local"));

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            post.HandleAsync(new PostEntryCommand(id, "local")));

        Assert.Contains("unbalanced", ex.Message, StringComparison.OrdinalIgnoreCase);
        var saved = await store.FindEntryAsync(id);
        Assert.Equal(JournalEntryStatus.Draft, saved!.Status);
        Assert.Equal(0.25m, saved.Imbalance);
        var posted = await store.GetAuditRecordsAsync(new[] { LedgerAction.Posted }, 10);
        Assert.DoesNotContain(posted, r => r.JournalEntryId == id);
    }

    [Fact]
    public async Task Entry_with_one_line_is_refused()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var (period, expense, _) = await SeedAsync(scope.Db);
        var (create, post, _, _, store) = Uses(scope.Db);

        var id = await create.HandleAsync(new CreateDraftEntryCommand(
            LedgerTestData.Day, "Fake Vendor 1 purchase", period.Id,
            new List<DraftPostingLine> { new(expense.Id, 10.50m, null) }, "local"));

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            post.HandleAsync(new PostEntryCommand(id, "local")));

        Assert.Contains("2 postings", ex.Message, StringComparison.Ordinal);
        Assert.Equal(JournalEntryStatus.Draft, (await store.FindEntryAsync(id))!.Status);
    }

    [Fact]
    public async Task Reverse_links_both_ways_and_writes_an_audit_row()
    {
        Guid originalId;
        Guid reversalId;
        using var provider = Provider();
        using (var scope = new Scope(provider))
        {
            var (period, expense, checking) = await SeedAsync(scope.Db);
            var (create, post, reverse, _, _) = Uses(scope.Db);
            originalId = await create.HandleAsync(Balanced(period, expense, checking, "CHK-1042"));
            await post.HandleAsync(new PostEntryCommand(originalId, "local"));

            await Assert.ThrowsAsync<LedgerRuleException>(() =>
                reverse.HandleAsync(new ReverseEntryCommand(originalId, LedgerTestData.Day, "   ", "local")));

            reversalId = await reverse.HandleAsync(
                new ReverseEntryCommand(originalId, LedgerTestData.Day, "Fake reversal", "local"));
        }

        using (var scope = new Scope(provider))
        {
            var store = new EfLedgerStore(scope.Db);
            var original = await store.FindEntryAsync(originalId);
            var reversal = await store.FindEntryAsync(reversalId);

            Assert.NotNull(original);
            Assert.NotNull(reversal);
            Assert.Equal(JournalEntryStatus.Reversed, original!.Status);
            Assert.Equal(JournalEntryStatus.Posted, reversal!.Status);
            Assert.Equal(reversalId, original.ReversedByEntryId);
            Assert.Equal(originalId, reversal.ReversesEntryId);
            Assert.Equal("CHK-1042", original.Reference);
            Assert.Equal("CHK-1042", reversal.Reference);
            Assert.Equal(2, await scope.Db.JournalEntries.CountAsync());

            var audit = await store.GetAuditRecordsAsync(new[] { LedgerAction.Reversed }, 10);
            var row = Assert.Single(audit);
            Assert.Equal(LedgerAction.Reversed, row.Action);
            Assert.Equal(reversalId, row.JournalEntryId);
            Assert.Equal("entry reversed", row.Details);
            Assert.Equal("local", row.LocalUserId);
        }
    }

    [Fact]
    public async Task A_reversal_never_shows_the_reference_of_the_entry_it_reverses()
    {
        // BG-162: the typed reference "JE-1" showed twice. Read back from the stored rows, so old books are covered.
        using var provider = Provider();
        using var scope = new Scope(provider);
        var (period, expense, checking) = await SeedAsync(scope.Db);
        var (create, post, reverse, _, _) = Uses(scope.Db);
        var id = await create.HandleAsync(Balanced(period, expense, checking, "JE-1"));
        await post.HandleAsync(new PostEntryCommand(id, "local"));
        var reversalId = await reverse.HandleAsync(new ReverseEntryCommand(id, LedgerTestData.Day, "Fake reversal", "local"));

        var lines = await new EfLedgerStore(scope.Db).GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue);

        Assert.All(lines.Where(l => l.EntryId == id), l => Assert.Equal("JE-1", l.Reference));
        Assert.All(lines.Where(l => l.EntryId == reversalId), l => Assert.Equal("JE-1-R", l.Reference));
    }

    [Fact]
    public async Task Reversal_in_a_locked_period_is_refused()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var (period, expense, checking) = await SeedAsync(scope.Db);
        var (create, post, reverse, lockPeriod, store) = Uses(scope.Db);
        var id = await create.HandleAsync(Balanced(period, expense, checking, null));
        await post.HandleAsync(new PostEntryCommand(id, "local"));
        await lockPeriod.HandleAsync(new LockPeriodCommand(period.Id, "local"));

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            reverse.HandleAsync(new ReverseEntryCommand(id, LedgerTestData.Day, "Fake reversal", "local")));

        Assert.Contains("locked", ex.Message, StringComparison.OrdinalIgnoreCase);
        var original = await store.FindEntryAsync(id);
        Assert.Equal(JournalEntryStatus.Posted, original!.Status);
        Assert.Null(original.ReversedByEntryId);
        Assert.Equal(1, await scope.Db.JournalEntries.CountAsync());
        Assert.Empty(await store.GetAuditRecordsAsync(new[] { LedgerAction.Reversed }, 10));
    }

    [Fact]
    public async Task General_ledger_shows_the_reference_instead_of_the_guid()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var (period, expense, checking) = await SeedAsync(scope.Db);
        var (create, post, _, _, store) = Uses(scope.Db);

        var withReference = await create.HandleAsync(Balanced(period, expense, checking, "  CHK-1042  "));
        await post.HandleAsync(new PostEntryCommand(withReference, "local"));
        var bare = await create.HandleAsync(Balanced(period, expense, checking, "   "));
        await post.HandleAsync(new PostEntryCommand(bare, "local"));

        var lines = await store.GetLedgerLinesAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(4, lines.Count);
        Assert.All(lines.Where(l => l.EntryId == withReference), l => Assert.Equal("CHK-1042", l.Reference));
        Assert.All(lines.Where(l => l.EntryId == bare), l => Assert.Null(l.Reference));

        var report = await ReportFor(store).HandleAsync(new ReportQuery(ReportKind.GeneralLedger, 2026));
        var entryColumn = report.Report.Rows.Select(r => r[2]).ToList();

        Assert.Equal(4, entryColumn.Count);
        Assert.Equal(new[] { "JE-1", "JE-2" }, entryColumn.Distinct().Order().ToArray());
        var referenceAt = report.Report.Columns.ToList().IndexOf("Reference");
        Assert.True(referenceAt >= 0);
        Assert.Equal(2, report.Report.Rows.Count(r => r[referenceAt] == "CHK-1042"));
        Assert.Equal(2, report.Report.Rows.Count(r => r[referenceAt] == ""));
    }

    [Fact]
    public async Task Search_text_finds_a_reference_with_spaces_and_still_finds_the_memo()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var (period, expense, checking) = await SeedAsync(scope.Db);
        var (create, post, _, _, store) = Uses(scope.Db);

        var id = await create.HandleAsync(Balanced(period, expense, checking, "Pay stub period 01"));
        await post.HandleAsync(new PostEntryCommand(id, "local"));
        var search = new SearchJournalEntries(store);

        foreach (var text in new[] { "pay stub period", "vendor 1 purchase" })
        {
            var hits = await search.HandleAsync(new JournalSearch(null, null, null, null, null, text));
            Assert.Equal(id, Assert.Single(hits).EntryId);
        }

        Assert.Empty(await search.HandleAsync(new JournalSearch(null, null, null, null, null, "no such text")));
    }

    [Fact]
    public async Task Reference_longer_than_100_characters_is_refused()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var (period, expense, checking) = await SeedAsync(scope.Db);
        var (create, _, _, _, store) = Uses(scope.Db);

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            create.HandleAsync(Balanced(period, expense, checking, new string('A', 101))));

        Assert.Contains("100", ex.Message, StringComparison.Ordinal);
        Assert.Empty(await scope.Db.JournalEntries.ToListAsync());
        Assert.Empty(await store.GetAuditRecordsAsync(new[] { LedgerAction.DraftCreated }, 10));
    }

    private static CreateDraftEntryCommand Balanced(Period period, Account expense, Account checking, string? reference)
        => new(LedgerTestData.Day, "Fake Vendor 1 purchase", period.Id,
            new List<DraftPostingLine>
            {
                new(expense.Id, 40.00m, null),
                new(checking.Id, -40.00m, null),
            }, "local", reference);

    private static async Task<(Period Period, Account Expense, Account Checking)> SeedAsync(OfflineCPADbContext db)
    {
        var period = LedgerTestData.YearPeriod();
        var expense = LedgerTestData.Expense();
        var checking = LedgerTestData.Checking();
        db.AddRange(period, expense, checking);
        await db.SaveChangesAsync();
        return (period, expense, checking);
    }

    private static (CreateDraftEntry Create, PostEntry Post, ReverseEntry Reverse, LockPeriod Lock, EfLedgerStore Store) Uses(
        OfflineCPADbContext db)
    {
        var store = new EfLedgerStore(db);
        var clock = new FakeClock();
        var masker = new MaskingPiiMasker();
        var dispatcher = new DomainEventDispatcher(store);
        return (
            new CreateDraftEntry(store, clock, masker, dispatcher),
            new PostEntry(store, clock, masker, dispatcher),
            new ReverseEntry(store, clock, masker, dispatcher),
            new LockPeriod(store, clock, dispatcher),
            store);
    }

    private static BuildReport ReportFor(ILedgerStore store)
    {
        var maps = new QuietTaxMaps();
        return new BuildReport(store, new FakeImportStore(), new QuietSettings(), maps, new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), maps), new FakePaperStore());
    }

    private sealed class QuietSettings : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(null);
    }

    private sealed class QuietTaxMaps : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => throw new NotSupportedException();
        public int LatestYear(string chart) => 2026;
        public IReadOnlyList<int> YearsFor(string chart) => Array.Empty<int>();
        public decimal Form1099Threshold(int taxYear) => 0m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 0m;
            sourceUrl = null;
            return false;
        }
    }
}
