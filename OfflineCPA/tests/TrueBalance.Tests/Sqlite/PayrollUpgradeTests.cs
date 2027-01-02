using Application.Ledger;
using Application.Payroll;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// BG-376: books holding a payroll row saved before runs had a person, a tax type or a pay date still open. The row keeps
/// its money, asks for details instead of guessing them, and a new run and a tax payment save on the same books.
/// </summary>
public sealed class PayrollUpgradeTests : SqliteStoreTestBase
{
    private const string LastLegacyPayrollMigration = "20261230152613_TaxPayments";

    [Fact]
    public async Task Legacy_payroll_rows_open_need_details_and_new_runs_and_payments_save()
    {
        var keys = new TestBooksKeyStore();
        string Id(Guid id) => id.ToString().ToUpperInvariant();
        var (recordId, lineId, account) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await using (var provider = Provider(keys))
        {
            var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
                .UseSqlite("Data Source=" + DatabasePath)
                .AddInterceptors(provider.GetRequiredService<SqliteTempStoreInterceptor>())
                .Options;
            await using var old = new SqliteOfflineCPADbContext(options);
            await old.Database.GetService<IMigrator>().MigrateAsync(LastLegacyPayrollMigration);
            await old.Database.ExecuteSqlAsync(
                $"""INSERT INTO "Accounts" ("Id","Name","Code","Type","IsMeals","IsActive","Kind") VALUES ({Id(account)},'Checking','1000',0,0,1,0)""");
            await old.Database.ExecuteSqlAsync(
                $"""INSERT INTO "PayrollRecords" ("Id","PeriodStart","PeriodEnd","Gross","Net","WageAccountId","NetAccountId","CreatedUtc") VALUES ({Id(recordId)},'2026-03-01','2026-03-31','1000.0','900.0',{Id(account)},{Id(account)},'2026-03-31 00:00:00')""");
            await old.Database.ExecuteSqlAsync(
                $"""INSERT INTO "PayrollWithholdingLines" ("Id","AccountId","Label","Amount","PayrollRecordId") VALUES ({Id(lineId)},{Id(account)},'Federal','100.0',{Id(recordId)})""");
        }

        using var current = Provider(keys);
        var now = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        using (var scope = new Scope(current))
        {
            var store = new EfPayrollStore(scope.Db);
            var legacy = Assert.Single(await store.ListAsync());
            Assert.Equal(new DateOnly(2026, 3, 31), legacy.PayDate);
            Assert.Null(legacy.PersonLabel);
            Assert.True(legacy.NeedsDetails);
            var line = Assert.Single(legacy.Withholdings);
            Assert.Null(line.TaxType);
            Assert.Null(line.Side);
            Assert.Equal(100m, line.Amount);

            // Post the legacy row's entry, so the year view counts it.
            var ledger = new EfLedgerStore(scope.Db);
            var period = await ledger.ForDateAsync(legacy.PeriodEnd);
            var entry = JournalEntry.CreateDraft(legacy.PeriodEnd, "Payroll", period,
                [Posting.Create(account, 100m), Posting.Create(account, -100m)], now);
            entry.Post(period, now);
            await ledger.AddEntryAsync(entry);
            legacy.MarkPosted(entry.Id, now);
            await store.SaveChangesAsync();

            var year = await new GetPayrollYear(store, store, ledger, new FlowEntryReads(ledger, new EfBookLinkStore(scope.Db)))
                .GetAsync(2026);
            Assert.Equal(1, year.RunCount);
            var person = Assert.Single(year.People);
            Assert.Null(person.PersonLabel);
            Assert.True(person.NeedsDetails);
            Assert.Equal(0m, person.Box2FederalWithheld);

            await store.AddAsync(PayrollRecord.Create(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30),
                new DateOnly(2026, 4, 30), "Employee B", 1000m, 900m, account, account,
                [PayrollWithholdingLine.Create(account, "Federal", 100m, PayrollTaxType.FederalIncome, PayrollSide.Employee, null)],
                now));
            await store.AddPaymentAsync(PayrollTaxPayment.Create(Guid.NewGuid(), new DateOnly(2026, 5, 15), PayrollForm.Form941,
                2026, 2, account, [PayrollTaxPaymentLine.Create(account, 100m)], now));
        }

        using var reread = new Scope(current);
        var books = new EfPayrollStore(reread.Db);
        Assert.Equal(2, (await books.ListAsync()).Count);
        Assert.Equal(100m, Assert.Single(await books.ListPaymentsAsync()).Total);
    }
}
