using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Ledger;

/// <summary>Opening balances on the encrypted SQLite store. Amounts are fake.</summary>
public sealed class OpeningBalanceTests : SqliteStoreTestBase
{
    private static readonly DateOnly OpeningDay = new(2025, 12, 31);

    [Fact]
    public void Each_chart_uses_its_seeded_equity_code()
    {
        Assert.Equal("3000", PostOpeningBalances.EquityCodeFor("household"));
        Assert.Equal("3000", PostOpeningBalances.EquityCodeFor("sole-proprietor"));
        Assert.Equal("3100", PostOpeningBalances.EquityCodeFor("s-corporation"));
        Assert.Null(PostOpeningBalances.EquityCodeFor("partnership"));
    }

    [Fact]
    public async Task First_post_refuses_an_unbalanced_set_and_a_second_run_reverses()
    {
        using var provider = Provider();
        Guid firstId;
        Guid secondId;
        Guid checkingId;
        Guid equityId;
        using (var scope = new Scope(provider))
        {
            var books = await SeedHouseholdAsync(scope.Db);
            checkingId = books.Checking.Id;
            equityId = books.Equity.Id;
            var use = Use(scope.Db);

            var first = await use.HandleAsync(new PostOpeningBalancesCommand(Balanced(books, equityCredit: -84.50m), "local"));
            firstId = first.EntryId;
            Assert.Equal(OpeningDay, first.EntryDate);
            Assert.Null(first.ReversedEntryId);

            var saved = await scope.Db.JournalEntries.Include(e => e.Postings).SingleAsync();
            Assert.Equal(JournalEntryStatus.Posted, saved.Status);
            Assert.Equal(OpeningDay, saved.Date);
            Assert.Equal("OB", saved.Reference);
            Assert.Equal(0m, saved.Postings.Sum(p => p.Amount));
            Assert.Equal(-84.50m, saved.Postings.Single(p => p.AccountId == equityId).Amount);
            Assert.Equal(100.00m, saved.Postings.Single(p => p.AccountId == checkingId).Amount);

            var unbalanced = Balanced(books, equityCredit: -84.49m);
            var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
                use.HandleAsync(new PostOpeningBalancesCommand(unbalanced, "local")));
            Assert.Contains("unbalanced", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await scope.Db.JournalEntries.CountAsync());
            Assert.Equal(JournalEntryStatus.Posted, (await scope.Db.JournalEntries.SingleAsync()).Status);
            Assert.Empty(await new EfLedgerStore(scope.Db).GetAuditRecordsAsync(new[] { LedgerAction.Reversed }, 10));

            var second = await use.HandleAsync(new PostOpeningBalancesCommand(Balanced(books, equityCredit: -54.75m, checking: 80.00m, equipment: 10.00m, card: -20.25m, loan: -15.00m), "local"));
            secondId = second.EntryId;
            Assert.Equal(firstId, second.ReversedEntryId);
        }

        using (var scope = new Scope(provider))
        {
            var entries = await scope.Db.JournalEntries.Include(e => e.Postings).ToListAsync();
            Assert.Equal(3, entries.Count);

            var original = entries.Single(e => e.Id == firstId);
            var reversal = entries.Single(e => e.ReversesEntryId == firstId);
            var posted = entries.Single(e => e.Id == secondId);

            Assert.Equal(JournalEntryStatus.Reversed, original.Status);
            Assert.Equal(reversal.Id, original.ReversedByEntryId);
            Assert.Equal(JournalEntryStatus.Posted, reversal.Status);
            Assert.Equal(OpeningDay, reversal.Date);
            Assert.Equal(firstId, reversal.ReversesEntryId);
            Assert.Equal(original.Postings.Sum(p => p.Amount), -reversal.Postings.Sum(p => p.Amount));
            Assert.All(original.Postings, line =>
                Assert.Equal(-line.Amount, reversal.Postings.Single(p => p.AccountId == line.AccountId).Amount));

            Assert.Equal(JournalEntryStatus.Posted, posted.Status);
            Assert.Null(posted.ReversesEntryId);
            Assert.Equal(OpeningDay, posted.Date);
            Assert.Equal("OB", posted.Reference);
            Assert.Equal(0m, posted.Postings.Sum(p => p.Amount));
            Assert.Equal(80.00m, posted.Postings.Single(p => p.AccountId == checkingId).Amount);
            Assert.Equal(-54.75m, posted.Postings.Single(p => p.AccountId == equityId).Amount);

            var audits = await scope.Db.LedgerAuditRecords.Where(r => r.Action == LedgerAction.Reversed).ToListAsync();
            var audit = Assert.Single(audits);
            Assert.Equal(reversal.Id, audit.JournalEntryId);
            Assert.Equal("EntryReversed", audit.EventType);
            Assert.Equal("entry reversed", audit.Details);
        }
    }

    [Fact]
    public async Task Missing_equity_code_posts_nothing()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var books = await SeedHouseholdAsync(scope.Db, includeEquity: false);
        var lines = new List<OpeningBalanceLine>
        {
            new(books.Checking.Id, 10.00m),
            new(books.Card.Id, -10.00m)
        };

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            Use(scope.Db).HandleAsync(new PostOpeningBalancesCommand(lines, "local")));

        Assert.Contains("3000", ex.Message, StringComparison.Ordinal);
        Assert.Contains("not in this chart", ex.Message, StringComparison.Ordinal);
        Assert.Empty(await scope.Db.JournalEntries.ToListAsync());
        Assert.Empty(await scope.Db.LedgerAuditRecords.ToListAsync());
    }

    [Fact]
    public async Task S_corporation_posts_against_retained_earnings_not_capital_stock()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var cash = Account("1000", "Cash", AccountType.Asset);
        var stock = Account("3000", "Capital Stock", AccountType.Equity);
        var retained = Account("3100", "Retained Earnings", AccountType.Equity);
        await SaveChartAsync(scope.Db, "s-corporation", cash, stock, retained);

        var posted = await Use(scope.Db).HandleAsync(new PostOpeningBalancesCommand(new List<OpeningBalanceLine>
        {
            new(cash.Id, 50.00m),
            new(retained.Id, -50.00m)
        }, "local"));

        var entry = await scope.Db.JournalEntries.Include(e => e.Postings).SingleAsync();
        Assert.Equal(posted.EntryId, entry.Id);
        Assert.Equal(-50.00m, entry.Postings.Single(p => p.AccountId == retained.Id).Amount);
        Assert.DoesNotContain(entry.Postings, p => p.AccountId == stock.Id);
    }

    [Fact]
    public async Task Current_figures_are_the_live_entry_with_signs_kept_after_repeated_posts()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var books = await SeedHouseholdAsync(scope.Db);
        var use = Use(scope.Db);
        Assert.Empty(await use.CurrentAsync());

        await use.HandleAsync(new PostOpeningBalancesCommand(Balanced(books, equityCredit: -84.50m), "local"));
        await use.HandleAsync(new PostOpeningBalancesCommand(Balanced(books, equityCredit: -54.50m, checking: 70.00m), "local"));
        // An overdrawn bank account is a credit, and a card paid past zero is a debit.
        await use.HandleAsync(new PostOpeningBalancesCommand(new List<OpeningBalanceLine>
        {
            new(books.Checking.Id, -40.00m),
            new(books.Card.Id, 10.00m),
            new(books.Equity.Id, 30.00m)
        }, "local"));

        var current = (await use.CurrentAsync()).ToDictionary(l => l.AccountId, l => l.Amount);
        Assert.Equal(3, current.Count);
        Assert.Equal(-40.00m, current[books.Checking.Id]);
        Assert.Equal(10.00m, current[books.Card.Id]);
        Assert.Equal(30.00m, current[books.Equity.Id]);

        var entries = await scope.Db.JournalEntries.ToListAsync();
        Assert.Equal(2, entries.Count(e => e.Status == JournalEntryStatus.Reversed));
        Assert.Equal(2, entries.Count(e => e.ReversesEntryId != null));
    }

    private static List<OpeningBalanceLine> Balanced(Household books, decimal equityCredit, decimal checking = 100.00m, decimal equipment = 40.00m, decimal card = -25.50m, decimal loan = -30.00m)
        => new()
        {
            new(books.Checking.Id, checking),
            new(books.Equipment.Id, equipment),
            new(books.Card.Id, card),
            new(books.Loan.Id, loan),
            new(books.Equity.Id, equityCredit)
        };

    private static PostOpeningBalances Use(OfflineCPADbContext db)
    {
        var store = new EfLedgerStore(db);
        return new PostOpeningBalances(store, new EfBookSettingsStore(db), new FakeClock(), new MaskingPiiMasker(), new DomainEventDispatcher(store));
    }

    private static async Task<Household> SeedHouseholdAsync(OfflineCPADbContext db, bool includeEquity = true)
    {
        var checking = Account("1000", "Checking Account", AccountType.Asset);
        var card = Account("2000", "Credit Card", AccountType.Liability);
        var loan = Account("2100", "Loan", AccountType.Liability);
        var equipment = Account("1500", "Equipment", AccountType.Asset);
        var equity = Account("3000", "Opening Balances", AccountType.Equity);
        var accounts = new List<Account> { checking, card, loan, equipment };
        if (includeEquity)
            accounts.Add(equity);
        await SaveChartAsync(db, "household", accounts.ToArray());
        return new Household(checking, card, loan, equipment, equity);
    }

    private static async Task SaveChartAsync(OfflineCPADbContext db, string chart, params Account[] accounts)
    {
        db.BookSettings.Add(new BookSettings { Id = BookSettings.SingleId, Chart = chart, TaxYear = 2026 });
        db.Add(Period.Create("Fake Period", OpeningDay, new DateOnly(2026, 12, 31)));
        db.AddRange(accounts);
        await db.SaveChangesAsync();
    }

    private static Account Account(string code, string name, AccountType type)
        => new() { Code = code, Name = name, Type = type };

    private sealed record Household(Account Checking, Account Card, Account Loan, Account Equipment, Account Equity);
}
