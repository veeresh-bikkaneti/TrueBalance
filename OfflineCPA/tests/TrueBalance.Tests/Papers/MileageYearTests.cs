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
        // BG-152/157 supersede BG-142 here: miles keep their exact value up to two decimal
        // places, and a value with more precision is refused instead of rounded or kept.
        var mileage = new FakeMileageLogStore();
        var ledger = StoreWith(YearPeriod());
        var add = new AddTrip(mileage, Masker, ledger, new FakeClock(), new FakeBookSettingsStore());
        await add.HandleAsync(new AddTripCommand(new DateOnly(2026, 3, 1), "Client call", 12.34m,
            10051.5m, 10063.845m, "Client", "Home", "Sedan"));
        await add.HandleAsync(new AddTripCommand(new DateOnly(2026, 3, 2), "Site visit", 7.77m,
            10063.845m, 10071.622m, "Site", "Home", "Sedan"));

        var year = await new GetMileageLog(mileage, new FakeClock()).HandleAsync(2026);

        Assert.Equal(new[] { 12.34m, 7.77m }, year.Trips.Select(t => t.Miles).ToArray());
        Assert.Equal(20.11m, year.TotalBusinessMiles);
        Assert.Equal(20.11m, year.TotalMiles);
        var sedan = Assert.Single(year.ByVehicle);
        Assert.Equal(20.11m, sedan.BusinessMiles);
        Assert.Equal(20.11m, sedan.TotalMiles);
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
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 3, 1), "Client call", 12.34m,
            10051.5m, 10063.845m, "Client", "Home", "Sedan", null, false));
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 3, 2), "Site visit", 10.50m,
            10063.845m, 10074.345m, "Site", "Home", "Sedan", null, false));
        var ledger = StoreWith(YearPeriod());

        var result = await ReportFor(ledger, mileage).HandleAsync(new ReportQuery(ReportKind.MileageLog, 2026));

        Assert.Contains(result.Report.Rows, r => r[3] == "12.34");
        Assert.Contains(result.Report.Rows, r => r[3] == "10.5");
        var total = Assert.Single(result.Report.Rows, r => r[1] == "Total business miles");
        Assert.Equal("22.84", total[3]);
    }

    [Fact]
    public async Task A_trip_dated_in_a_locked_year_is_refused_and_nothing_is_saved()
    {
        // BG-150: the lock guard covers the mileage write path, not only journal entries.
        var mileage = new FakeMileageLogStore();
        var period = YearPeriod();
        var ledger = StoreWith(period);
        period.Lock(LedgerTestData.Now);
        var add = new AddTrip(mileage, Masker, ledger, new FakeClock(), new FakeBookSettingsStore());

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() => add.HandleAsync(
            new AddTripCommand(new DateOnly(2026, 2, 4), "Client call", 10m, 0m, 0m, "Client", "Home", "Sedan")));

        Assert.Contains("locked", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(mileage.Entries);
    }

    [Fact]
    public async Task Miles_alone_are_accepted_and_the_odometer_pair_must_agree()
    {
        // BG-152: no odometer at all is fine; exactly one reading is not.
        var mileage = new FakeMileageLogStore();
        var ledger = StoreWith(YearPeriod());
        var add = new AddTrip(mileage, Masker, ledger, new FakeClock(), new FakeBookSettingsStore());

        var id = await add.HandleAsync(new AddTripCommand(new DateOnly(2026, 6, 2), "Client call", 10m,
            0m, 0m, "Client", "Home", "Sedan"));
        Assert.NotEqual(Guid.Empty, id);

        foreach (var (start, end) in new[] { (100m, 0m), (0m, 100m) })
        {
            var ex = await Assert.ThrowsAsync<ArgumentException>(() => add.HandleAsync(
                new AddTripCommand(new DateOnly(2026, 6, 3), "Client call", 10m, start, end, "Client", "Home", "Sedan")));
            Assert.Equal("Enter both odometer readings, or leave both blank.", ex.Message);
        }

        // The pair must also agree with the miles: end before start, or miles past the gap.
        var backwards = await Assert.ThrowsAsync<ArgumentException>(() => add.HandleAsync(
            new AddTripCommand(new DateOnly(2026, 6, 3), "Client call", 10m, 100m, 90m, "Client", "Home", "Sedan")));
        Assert.Equal("Miles must fit between the odometer readings.", backwards.Message);
        var tooFar = await Assert.ThrowsAsync<ArgumentException>(() => add.HandleAsync(
            new AddTripCommand(new DateOnly(2026, 6, 3), "Client call", 50m, 100m, 120m, "Client", "Home", "Sedan")));
        Assert.Equal("Miles must fit between the odometer readings.", tooFar.Message);

        Assert.Single(mileage.Entries);
    }

    [Fact]
    public void Zero_negative_and_over_two_decimal_miles_are_refused_with_a_plain_message()
    {
        // BG-152/BG-157: every refusal is one plain sentence, never raw .NET exception text.
        foreach (var (miles, expected) in new[]
                 {
                     (0m, "Miles must be greater than zero."),
                     (-5m, "Miles must be greater than zero."),
                     (12.345m, "Miles can have at most two decimal places."),
                 })
        {
            var ex = Assert.Throws<ArgumentException>(() => MileageLogEntry.Record(
                new DateOnly(2026, 6, 2), "Client call", miles, 0m, 0m, "Client", "Home", "Sedan", null, false));
            Assert.Equal(expected, ex.Message);
            Assert.DoesNotContain("Parameter", ex.Message, StringComparison.Ordinal);
        }

        // Amounts follow the same rule through Money.Validated: one plain sentence that names
        // no parameter (the old text began with the caller's parameter name).
        var amount = Assert.Throws<LedgerRuleException>(() => Domain.Ledger.Money.Validated(12.345m));
        Assert.Equal("That amount has more than 2 decimal places (12.345); amounts are not rounded automatically.",
            amount.Message);
        Assert.DoesNotContain("Parameter", amount.Message, StringComparison.Ordinal);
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
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), new FakeTaxMapCatalog()),
            new FakePaperStore());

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
