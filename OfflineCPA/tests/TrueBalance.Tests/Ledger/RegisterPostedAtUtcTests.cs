using System.Text.Json;
using Application.Ledger;
using Domain.Entities;
using Infrastructure.Data;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Ledger;

/// <summary>BG-390: the register's postedAtUtc comes back from encrypted SQLite as a UTC instant, with a "Z" on the wire.</summary>
public sealed class RegisterPostedAtUtcTests : SqliteStoreTestBase
{
    [Fact]
    public async Task Register_posted_at_reads_back_as_utc_through_sqlite()
    {
        var keys = new TestBooksKeyStore();
        var postedAt = new DateTime(2027, 1, 1, 5, 30, 0, DateTimeKind.Utc);
        Guid checkingId;

        using (var provider = Provider(keys))
        using (var scope = new Scope(provider))
        {
            var period = LedgerTestData.YearPeriod();
            var checking = LedgerTestData.Checking();
            var expense = LedgerTestData.Expense();
            scope.Db.AddRange(period, checking, expense);
            await scope.Db.SaveChangesAsync();
            checkingId = checking.Id;

            var entry = JournalEntry.CreateDraft(new DateOnly(2026, 12, 31), "Fake late purchase", period,
                new List<Posting>
                {
                    Posting.Create(expense.Id, 12m, "Fake late purchase"),
                    Posting.Create(checking.Id, -12m, "Fake late purchase"),
                }, LedgerTestData.Now);
            entry.Post(period, postedAt);

            var store = new EfLedgerStore(scope.Db);
            await store.AddEntryAsync(entry);
            await store.SaveChangesAsync();
        }

        using (var provider = Provider(keys))
        using (var scope = new Scope(provider))
        {
            var register = await new GetAccountRegister(new EfLedgerStore(scope.Db))
                .HandleAsync(checkingId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

            Assert.NotNull(register);
            var row = Assert.Single(register!.Rows);
            Assert.NotNull(row.PostedAtUtc);
            Assert.Equal(DateTimeKind.Utc, row.PostedAtUtc!.Value.Kind);
            Assert.Equal(postedAt, row.PostedAtUtc);
            Assert.EndsWith("Z\"", JsonSerializer.Serialize(row.PostedAtUtc));
        }
    }
}
