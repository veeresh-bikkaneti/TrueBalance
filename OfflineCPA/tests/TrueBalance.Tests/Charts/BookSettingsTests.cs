using Application.Charts;
using Application.Interfaces;
using Domain.Entities;
using Infrastructure.Data;
using Infrastructure.Services;
using Infrastructure.TaxMaps;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace TrueBalance.Tests.Charts;

public class BookSettingsTests
{
    private static string MapsDirectory => Path.Combine(AppContext.BaseDirectory, "tax-maps");

    private static OfflineCPADbContext NewDb() => new(new DbContextOptionsBuilder<OfflineCPADbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private sealed class SettingsFake(OfflineCPADbContext db) : IBookSettingsStore
    {
        public async Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default) =>
            await db.BookSettings.SingleOrDefaultAsync(cancellationToken);
    }

    [Fact]
    public async Task Settings_show_no_books_before_setup_and_the_chosen_kind_and_year_after()
    {
        using var db = NewDb();
        var catalog = new JsonTaxMapCatalog(MapsDirectory);
        var seeder = new JsonChartOfAccountsSeeder(db, catalog);
        var read = new GetBookSettings(seeder, catalog, new SettingsFake(db), new EfChartAccountCounter(db));

        var before = await read.ExecuteAsync();
        Assert.Null(before.Current);
        var sole = Assert.Single(before.Kinds, k => k.Kind == "sole-proprietor");
        Assert.Equal("Sole proprietor or single-member LLC", sole.Label);
        Assert.Contains(2026, sole.TaxYears);

        await seeder.SeedAsync("sole-proprietor", 2026);

        var after = await read.ExecuteAsync();
        Assert.NotNull(after.Current);
        Assert.Equal(("sole-proprietor", 2026), (after.Current!.Kind, after.Current.TaxYear));
        Assert.Equal("Schedule C", after.Current.TaxFormMap);
        Assert.True(after.Current.AccountCount > 0);
    }

    [Fact]
    public async Task A_year_with_no_map_is_refused_and_changes_nothing()
    {
        using var db = NewDb();
        var seeder = new JsonChartOfAccountsSeeder(db, new JsonTaxMapCatalog(MapsDirectory));

        var error = await Assert.ThrowsAsync<ArgumentException>(() => seeder.SeedAsync("sole-proprietor", 1999));

        Assert.Contains("1999", error.Message);
        Assert.Empty(db.Accounts.ToList());
        Assert.Empty(db.BookSettings.ToList());
    }

    [Fact]
    public async Task Setup_without_a_year_picks_the_latest_map()
    {
        using var db = NewDb();
        var catalog = new JsonTaxMapCatalog(MapsDirectory);

        await new JsonChartOfAccountsSeeder(db, catalog).SeedAsync("s-corporation");

        var settings = Assert.Single(db.BookSettings.ToList());
        Assert.Equal(catalog.LatestYear("s-corporation"), settings.TaxYear);
    }

    [Fact]
    public async Task A_different_year_after_setup_is_refused_and_changes_nothing()
    {
        using var db = NewDb();
        var seeder = new JsonChartOfAccountsSeeder(db, new JsonTaxMapCatalog(MapsDirectory));
        await seeder.SeedAsync("household", 2026);
        var accountsBefore = db.Accounts.Count();

        await Assert.ThrowsAsync<ArgumentException>(() => seeder.SeedAsync("household", 2025));

        Assert.Equal(accountsBefore, db.Accounts.Count());
        Assert.Equal(2026, Assert.Single(db.BookSettings.ToList()).TaxYear);
    }
}
