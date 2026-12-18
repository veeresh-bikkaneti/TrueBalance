using Application.Ledger;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Sqlite;

public sealed class EncryptedSqliteMoneyTests : SqliteStoreTestBase
{
    // Contract item 10a: money survives the encrypted SQLite file exactly.
    [Fact]
    public async Task Money_round_trips_exactly_through_the_encrypted_file()
    {
        using var provider = Provider();
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            var period = LedgerTestData.YearPeriod();
            db.AddRange(period, LedgerTestData.Expense(), LedgerTestData.Checking());
            await db.SaveChangesAsync();

            var store = new EfLedgerStore(db);
            var create = new CreateDraftEntry(store, new FakeClock(), new MaskingPiiMasker(), new DomainEventDispatcher(store));
            var post = new PostEntry(store, new FakeClock(), new MaskingPiiMasker(), new DomainEventDispatcher(store));

            var cents = await create.HandleAsync(new CreateDraftEntryCommand(
                LedgerTestData.Day, "Fake Vendor 1 cents", period.Id, new List<DraftPostingLine>
                {
                    new(LedgerTestData.Expense().Id, 0.10m, null),
                    new(LedgerTestData.Expense().Id, 0.20m, null),
                    new(LedgerTestData.Checking().Id, -0.30m, null),
                }, "fake-user"));
            await post.HandleAsync(new PostEntryCommand(cents, "fake-user"));

            var big = await create.HandleAsync(new CreateDraftEntryCommand(
                LedgerTestData.Day, "Fake Vendor 1 big", period.Id, new List<DraftPostingLine>
                {
                    new(LedgerTestData.Expense().Id, 12345678901234.56m, null),
                    new(LedgerTestData.Checking().Id, -12345678901234.56m, null),
                }, "fake-user"));
            await post.HandleAsync(new PostEntryCommand(big, "fake-user"));
        }

        // A fresh context reads the money back from the encrypted file.
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            var expenseId = LedgerTestData.Expense().Id;
            var amounts = (await db.Postings.Where(p => p.AccountId == expenseId).ToListAsync())
                .Select(p => p.Amount).Where(a => a > 0m).OrderBy(a => a).ToList();

            Assert.Equal(3, amounts.Count);
            Assert.Equal(0.10m, amounts[0]);
            Assert.Equal(0.20m, amounts[1]);
            Assert.Equal(0.30m, amounts[0] + amounts[1]);
            Assert.Equal(12345678901234.56m, amounts[2]);
        }
    }

    // Contract item 10b: a posted entry's balances match on SQLite and in memory.
    [Fact]
    public async Task A_posted_entrys_balances_match_between_sqlite_and_memory()
    {
        var period = LedgerTestData.YearPeriod();
        var accounts = LedgerTestData.FiveAccounts();
        var lines = new List<DraftPostingLine>
        {
            new(LedgerTestData.Expense().Id, 100m, null),
            new(LedgerTestData.Revenue().Id, -100m, null),
        };

        var sqlite = new List<Application.Interfaces.AccountBalance>();
        using (var provider = Provider())
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            db.AddRange(period);
            db.AddRange(accounts);
            await db.SaveChangesAsync();

            var store = new EfLedgerStore(db);
            var id = await new CreateDraftEntry(store, new FakeClock(), new MaskingPiiMasker(), new DomainEventDispatcher(store)).HandleAsync(
                new CreateDraftEntryCommand(LedgerTestData.Day, "Fake Vendor 1 purchase", period.Id, lines, "fake-user"));
            await new PostEntry(store, new FakeClock(), new MaskingPiiMasker(), new DomainEventDispatcher(store)).HandleAsync(new PostEntryCommand(id, "fake-user"));
            sqlite = (await store.GetAccountBalancesAsync()).ToList();
        }

        var memory = LedgerTestData.StoreWith(period, accounts);
        var memoryId = await new CreateDraftEntry(memory, new FakeClock(), new MaskingPiiMasker(), new DomainEventDispatcher(memory)).HandleAsync(
            new CreateDraftEntryCommand(LedgerTestData.Day, "Fake Vendor 1 purchase", period.Id, lines, "fake-user"));
        await new PostEntry(memory, new FakeClock(), new MaskingPiiMasker(), new DomainEventDispatcher(memory)).HandleAsync(new PostEntryCommand(memoryId, "fake-user"));
        var inMemory = (await memory.GetAccountBalancesAsync()).ToList();

        Assert.Equal(inMemory.Count, sqlite.Count);
        var expected = inMemory.ToDictionary(b => b.Code);
        foreach (var balance in sqlite)
        {
            Assert.Equal(expected[balance.Code].Balance, balance.Balance);
        }
    }
}
