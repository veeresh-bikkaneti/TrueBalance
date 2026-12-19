using Application.Charts;
using Application.Interfaces;
using Application.Mileage;
using Application.Papers;
using Application.Reports;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Papers.Kinds.Trip;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Vendors;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-142: the mileage log keeps the exact miles a trip was recorded with, and a trip dated
/// outside the book's tax year is refused instead of being saved and then hidden by the year
/// filter. Fake data only.
/// </summary>
public sealed class MileageYearTests
{
    private static readonly MaskingPiiMasker Masker = new();

    [Fact]
    public async Task A_trip_keeps_its_exact_miles_in_the_log_and_the_totals()
    {
        var mileage = new FakeMileageLogStore();
        var ledger = StoreWith(YearPeriod());
        var add = new AddTrip(mileage, Masker, ledger, new FakeClock(), new FakeBookSettingsStore());
        await add.HandleAsync(new AddTripCommand(new DateOnly(2026, 3, 1), "Client call", 12.345m,
            10051.5m, 10063.845m, "Client", "Home", "Sedan"));
        await add.HandleAsync(new AddTripCommand(new DateOnly(2026, 3, 2), "Site visit", 7.777m,
            10063.845m, 10071.622m, "Site", "Home", "Sedan"));

        var year = await new GetMileageLog(mileage).HandleAsync(2026);

        Assert.Equal(new[] { 12.345m, 7.777m }, year.Trips.Select(t => t.Miles).ToArray());
        Assert.Equal(20.122m, year.TotalBusinessMiles);
        Assert.Equal(20.122m, year.TotalMiles);
        var sedan = Assert.Single(year.ByVehicle);
        Assert.Equal(20.122m, sedan.BusinessMiles);
        Assert.Equal(20.122m, sedan.TotalMiles);
    }

    [Fact]
    public async Task A_trip_outside_the_books_tax_year_is_refused_and_nothing_is_saved()
    {
        var mileage = new FakeMileageLogStore();
        var ledger = StoreWith(YearPeriod());
        var add = new AddTrip(mileage, Masker, ledger, new FakeClock(), new FakeBookSettingsStore());

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() => add.HandleAsync(
            new AddTripCommand(new DateOnly(2025, 6, 2), "Old client call", 10m, 100m, 110m, "Client", "Home", "Sedan")));

        Assert.Equal("That trip is outside the 2026 books.", ex.Message);
        Assert.Empty(mileage.Entries);
        Assert.Empty(await ledger.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 100));
    }

    [Fact]
    public async Task A_trip_inside_the_books_tax_year_still_saves()
    {
        var mileage = new FakeMileageLogStore();
        var ledger = StoreWith(YearPeriod());

        var id = await new AddTrip(mileage, Masker, ledger, new FakeClock(), new FakeBookSettingsStore())
            .HandleAsync(new AddTripCommand(new DateOnly(2026, 6, 2), "Client call", 10m, 100m, 110m, "Client", "Home", "Sedan"));

        Assert.NotEqual(Guid.Empty, id);
        Assert.Single(mileage.Entries);
    }

    [Fact]
    public async Task The_mileage_report_shows_the_exact_stored_miles()
    {
        var mileage = new FakeMileageLogStore();
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 3, 1), "Client call", 12.345m,
            10051.5m, 10063.845m, "Client", "Home", "Sedan", null, false));
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 3, 2), "Site visit", 10.50m,
            10063.845m, 10074.345m, "Site", "Home", "Sedan", null, false));
        var ledger = StoreWith(YearPeriod());

        var result = await ReportFor(ledger, mileage).HandleAsync(new ReportQuery(ReportKind.MileageLog, 2026));

        Assert.Contains(result.Report.Rows, r => r[3] == "12.345");
        Assert.Contains(result.Report.Rows, r => r[3] == "10.5");
        var total = Assert.Single(result.Report.Rows, r => r[1] == "Total business miles");
        Assert.Equal("22.845", total[3]);
    }

    // No test host resolves paper destinations, so a construction test: the same registration line
    // KindsModule uses resolves TripDestination once book settings are registered, as DataModule does.
    [Fact]
    public void The_kind_module_registration_line_resolves_TripDestination_with_book_settings()
    {
        var services = new ServiceCollection();
        services.AddScoped<IMileageLogStore>(_ => new FakeMileageLogStore());
        services.AddScoped<ILedgerStore>(_ => new InMemoryLedgerStore());
        services.AddScoped<IClock>(_ => new FakeClock());
        services.AddScoped<IBookSettingsStore>(_ => new FakeBookSettingsStore());
        services.AddScoped<IPaperKindDestination, TripDestination>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.IsType<TripDestination>(scope.ServiceProvider.GetRequiredService<IPaperKindDestination>());
    }

    private static BuildReport ReportFor(InMemoryLedgerStore store, IMileageLogStore mileage)
        => new(store, new FakeImportStore(), new FakeBookSettingsStore(), new FakeTaxMapCatalog(), Masker,
            mileage, new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), new FakeTaxMapCatalog()));

    private sealed class FakeTaxMapCatalog : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(chart, taxYear, new List<string>(),
            new HashSet<string>(),
            new Dictionary<string, string>(), new Dictionary<string, string>());

        public int LatestYear(string chart) => 2026;

        public IReadOnlyList<int> YearsFor(string chart) => new[] { 2026 };

        public decimal Form1099Threshold(int taxYear) => 2000m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 2000m;
            sourceUrl = null;
            return false;
        }
    }
}
