using System.Text.RegularExpressions;
using Application.Charts;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Services;
using Infrastructure.TaxMaps;
using Microsoft.EntityFrameworkCore;

namespace TrueBalance.Tests;

public class ChartSeedTests
{
    private static readonly string[] Kinds = { "household", "sole-proprietor", "s-corporation" };

    private static string MapsDirectory => Path.Combine(AppContext.BaseDirectory, "tax-maps");

    private static OfflineCPADbContext NewDb() => new(new DbContextOptionsBuilder<OfflineCPADbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static string SeedPath(string kind)
    {
        return Path.Combine(AppContext.BaseDirectory, "Seed", $"{kind}.json");
    }

    [Theory]
    [InlineData("household")]
    [InlineData("sole-proprietor")]
    [InlineData("s-corporation")]
    public async Task Seed_file_exists_and_matches_its_kind(string kind)
    {
        var seed = await JsonChartOfAccountsSeeder.LoadFileAsync(SeedPath(kind));

        Assert.Equal(kind, seed.Kind);
        Assert.False(string.IsNullOrWhiteSpace(seed.DisplayName));
        Assert.NotEmpty(seed.Accounts);
    }

    [Theory]
    [InlineData("household")]
    [InlineData("sole-proprietor")]
    [InlineData("s-corporation")]
    public async Task Seed_account_codes_are_unique_and_well_formed(string kind)
    {
        var seed = await JsonChartOfAccountsSeeder.LoadFileAsync(SeedPath(kind));

        var codes = seed.Accounts.Select(a => a.Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, code => Assert.Matches(new Regex("^\\d{4}$"), code));
    }

    [Theory]
    [InlineData("household")]
    [InlineData("sole-proprietor")]
    [InlineData("s-corporation")]
    public async Task Seed_account_enums_parse(string kind)
    {
        var seed = await JsonChartOfAccountsSeeder.LoadFileAsync(SeedPath(kind));

        Assert.All(seed.Accounts, account =>
        {
            Assert.True(Enum.TryParse<AccountType>(account.Type, out _), $"Bad type '{account.Type}' on {account.Code}");
            Assert.False(string.IsNullOrWhiteSpace(account.TaxLineId), $"No tax line on {account.Code}");
        });
    }

    [Fact]
    public async Task S_corporation_seed_has_an_accumulated_depreciation_account()
    {
        var seed = await JsonChartOfAccountsSeeder.LoadFileAsync(SeedPath("s-corporation"));

        var account = Assert.Single(seed.Accounts, a => a.Name == "Accumulated Depreciation");
        Assert.Equal("1510", account.Code);
        Assert.Equal("Asset", account.Type);
    }

    [Fact]
    public void Supported_kinds_are_the_three_charts()
    {
        Assert.Equal(Kinds.OrderBy(k => k), new JsonChartOfAccountsSeeder(null!, null!).SupportedKinds.OrderBy(k => k));
    }

    [Fact]
    public async Task Seeded_balance_sheet_accounts_carry_their_kind()
    {
        using var db = NewDb();
        var seeder = new JsonChartOfAccountsSeeder(db, new JsonTaxMapCatalog(MapsDirectory));

        await seeder.SeedAsync("sole-proprietor", 2026);

        var byCode = db.Accounts.ToDictionary(a => a.Code);
        Assert.Equal(AccountKind.Bank, byCode["1000"].Kind);
        Assert.Equal(AccountKind.FixedAsset, byCode["1500"].Kind);
        Assert.Equal(AccountKind.AccumulatedDepreciation, byCode["1510"].Kind);
        Assert.Equal(AccountKind.Payable, byCode["2000"].Kind);
        Assert.Equal(AccountKind.CreditCard, byCode["2300"].Kind);
        Assert.Equal(AccountKind.PayrollLiability, byCode["2210"].Kind);
        Assert.Equal(AccountKind.PayrollLiability, byCode["2220"].Kind);
        Assert.Equal(AccountKind.PayrollLiability, byCode["2230"].Kind);
        Assert.Equal(AccountKind.PayrollLiability, byCode["2240"].Kind);
        Assert.Equal(AccountKind.PayrollLiability, byCode["2250"].Kind);
        Assert.Equal(AccountKind.OwnerDraws, byCode["3200"].Kind);
        Assert.Equal(AccountKind.OwnerContributions, byCode["3300"].Kind);
        // TD-087: Owner Equity carries its own kind so Schedule C can label it as starting
        // balances; income and expense accounts keep none.
        Assert.Equal(AccountKind.StartingBalances, byCode["3000"].Kind);
        Assert.Null(byCode["4000"].Kind);
        Assert.Null(byCode["4100"].Kind);
        Assert.Null(byCode["5800"].Kind);
    }

    [Fact]
    public async Task An_invalid_seed_kind_is_refused_and_changes_nothing()
    {
        using var db = NewDb();
        var seeder = new JsonChartOfAccountsSeeder(db, new JsonTaxMapCatalog(MapsDirectory));
        var seed = new ChartSeedFile
        {
            Kind = "sole-proprietor",
            DisplayName = "Fake chart",
            Accounts = new List<SeedAccount>
            {
                new() { Code = "9999", Name = "Fake Bad Kind", Type = "Asset", Kind = "nonsense" }
            }
        };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedAsync(seed));

        Assert.Contains("9999", error.Message);
        Assert.Contains("nonsense", error.Message);
        Assert.Empty(db.Accounts.ToList());
        Assert.Empty(db.BookSettings.ToList());
    }
}
