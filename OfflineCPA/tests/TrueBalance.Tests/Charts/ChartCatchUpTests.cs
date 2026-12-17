using System.Text.Json;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Infrastructure.Services;
using Infrastructure.TaxMaps;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Charts;

public sealed class ChartCatchUpTests : SqliteStoreTestBase
{
    private static readonly string[] LegacySoleProp =
    {
        "1000", "2000", "3000", "4000", "4900", "5000", "5100", "5200", "5300", "5400",
        "5500", "5600", "5700", "5800", "5900", "6000", "6100", "6200",
    };

    [Fact]
    public async Task Open_with_no_settings_adds_no_accounts()
    {
        using var provider = Open(new TestBooksKeyStore());
        using var scope = new Scope(provider);

        Assert.Equal(0, await scope.Db.Accounts.CountAsync());
        Assert.Null(await scope.Db.BookSettings.SingleOrDefaultAsync());
    }

    [Fact]
    public async Task Existing_books_gain_missing_accounts_and_keep_the_posted_entry()
    {
        var keys = new TestBooksKeyStore();
        Guid entryId;
        DateTime? postedAt;
        Guid debitAccount;
        Guid creditAccount;

        using (var provider = Open(keys))
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            Assert.Equal(0, await db.Accounts.CountAsync());

            var accounts = LegacySoleProp.Select(code => new Account
            {
                Code = code,
                Name = "Legacy " + code,
                Type = code.StartsWith('1') ? AccountType.Asset
                    : code.StartsWith('2') ? AccountType.Liability
                    : code.StartsWith('3') ? AccountType.Equity
                    : code.StartsWith('4') ? AccountType.Revenue
                    : AccountType.Expense,
                TaxLineId = "SCHC-NONE",
            }).ToList();
            var cash = accounts.Single(a => a.Code == "1000");
            var expense = accounts.Single(a => a.Code == "6200");
            var period = Period.Create("2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            var posted = new DateTime(2026, 6, 1, 12, 5, 0, DateTimeKind.Utc);
            var entry = JournalEntry.CreateDraft(
                new DateOnly(2026, 6, 1),
                "Fake supply run",
                period,
                new[] { Posting.Create(expense.Id, 40m), Posting.Create(cash.Id, -40m) },
                posted);
            entry.Post(period, posted);

            db.Add(period);
            db.AddRange(accounts);
            db.Add(entry);
            db.Add(new BookSettings { Chart = "sole-proprietor", TaxYear = 2026 });
            await db.SaveChangesAsync();

            entryId = entry.Id;
            postedAt = entry.PostedAtUtc;
            debitAccount = expense.Id;
            creditAccount = cash.Id;
        }

        int afterCatchUp;
        using (var provider = Open(keys))
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            var expected = await SeedCodes("sole-proprietor");
            var codes = await db.Accounts.Select(a => a.Code).ToListAsync();
            Assert.Equal(expected.OrderBy(c => c), codes.OrderBy(c => c));
            afterCatchUp = codes.Count;

            var entry = await db.JournalEntries.SingleAsync();
            var postings = await db.Postings.Where(p => p.JournalEntryId == entry.Id).ToListAsync();
            Assert.Equal(entryId, entry.Id);
            Assert.Equal(JournalEntryStatus.Posted, entry.Status);
            Assert.Equal(new DateOnly(2026, 6, 1), entry.Date);
            Assert.Equal("Fake supply run", entry.Memo);
            Assert.Equal(postedAt, entry.PostedAtUtc);
            Assert.Equal(2, postings.Count);
            Assert.Contains(postings, p => p.AccountId == debitAccount && p.Amount == 40m);
            Assert.Contains(postings, p => p.AccountId == creditAccount && p.Amount == -40m);
        }

        using (var provider = Open(keys))
        using (var scope = provider.CreateScope())
        {
            var again = await scope.ServiceProvider.GetRequiredService<IChartOfAccountsSeeder>()
                .SeedAsync("sole-proprietor", 2026);
            Assert.Equal(0, again);
            Assert.Equal(afterCatchUp, await scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>().Accounts.CountAsync());
        }

        using (var provider = Open(keys))
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            Assert.Equal(afterCatchUp, await db.Accounts.CountAsync());
            var entry = await db.JournalEntries.SingleAsync();
            Assert.Equal(entryId, entry.Id);
            Assert.Equal(JournalEntryStatus.Posted, entry.Status);
            Assert.Equal(postedAt, entry.PostedAtUtc);
            var debit = await db.Postings.Where(p => p.AccountId == debitAccount).ToListAsync();
            Assert.Equal(40m, debit.Sum(p => p.Amount));
        }
    }

    [Fact]
    public void Every_tax_map_line_has_a_tax_facts_row()
    {
        var root = RepoRoot();
        var facts = File.ReadAllLines(Path.Combine(root, "docs", "tax-facts.md"));
        Assert.Contains(facts, line => line.Contains("| form | line | what it holds | irs.gov page | tax year | tag |"));

        foreach (var file in Directory.GetFiles(Path.Combine(root, "tax-maps"), "*.json"))
        {
            using var map = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var line in map.RootElement.GetProperty("lines").EnumerateArray())
            {
                var id = line.GetProperty("id").GetString()!;
                Assert.Contains(facts, row => row.Split('|').Any(cell => cell.Trim() == id));
            }
        }
    }

    private ServiceProvider Open(IBooksKeyStore keys)
    {
        var services = new ServiceCollection();
        services.AddEncryptedSqliteStore(DatabasePath, keys);
        services.AddSingleton<ITaxMapCatalog>(new JsonTaxMapCatalog(Path.Combine(AppContext.BaseDirectory, "tax-maps")));
        services.AddScoped<IChartOfAccountsSeeder, JsonChartOfAccountsSeeder>();
        return services.BuildServiceProvider();
    }

    private static async Task<List<string>> SeedCodes(string chart)
    {
        var seed = await JsonChartOfAccountsSeeder.LoadFileAsync(
            Path.Combine(AppContext.BaseDirectory, "Seed", chart + ".json"));
        return seed.Accounts.Select(a => a.Code).ToList();
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Repo root not found above the test output.");
    }
}
