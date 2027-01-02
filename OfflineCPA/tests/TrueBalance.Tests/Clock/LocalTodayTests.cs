using Application.Charts;
using Application.Interfaces;
using Application.Vendors;
using Domain.Entities;
using TrueBalance.Tests.Contract;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Clock;

/// <summary>
/// BG-390: "today" and every default year come from the user's local date, not UTC. CI runs in UTC,
/// so the zone is pinned to America/Chicago. At 11:30 PM on Dec 31 in Chicago it is already Jan 1 in UTC,
/// and the default year must still be 2026. Each route test fails if its place reads UtcNow again.
/// </summary>
public sealed class LocalTodayTests : IDisposable
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-local-today", Guid.NewGuid().ToString("N"));

    public LocalTodayTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    /// <summary>
    /// 2027-01-01 at the given UTC hour, 30 minutes past. Hour 5 is 11:30 PM Dec 31 in Chicago (CST, UTC-6).
    /// Hour 6 is 12:30 AM Jan 1 in Chicago.
    /// </summary>
    private static IClock ClockAtUtcHour(int hour) => new FakeClock(new DateTime(2027, 1, 1, hour, 30, 0, DateTimeKind.Utc), Chicago);

    // The two moments the task names. The UTC year is 2027 at both, so only the 11:30 PM case tells UTC from local.
    public static TheoryData<int, int> LocalYearAt => new()
    {
        { 5, 2026 }, // 11:30 PM Dec 31 in Chicago: local year 2026, UTC year 2027
        { 6, 2027 }, // 12:30 AM Jan 1 in Chicago: local year 2027
    };

    [Fact]
    public void The_clock_gives_the_local_date_in_its_zone_not_the_UTC_date()
    {
        var clock = ClockAtUtcHour(5);

        Assert.Equal(new DateTime(2026, 12, 31, 23, 30, 0), clock.LocalNow);
        Assert.Equal(new DateOnly(2026, 12, 31), clock.Today);
        Assert.Equal(new DateOnly(2027, 1, 1), DateOnly.FromDateTime(clock.UtcNow));
    }

    [Theory]
    [MemberData(nameof(LocalYearAt))]
    public async Task Reports_default_the_year_and_cash_flow_range_to_the_local_year(int utcHour, int localYear)
    {
        // Fresh books: no book row, so the default year comes from the clock, not the book.
        await using var host = await TestHost.OpenFreshAsync(_root, ClockAtUtcHour(utcHour));

        var cashFlow = await host.GetAsync("/api/reports/cash-flow");
        Assert.Equal($"{localYear}-01-01", cashFlow.GetProperty("from").GetString());
        Assert.Equal($"{localYear}-12-31", cashFlow.GetProperty("to").GetString());

        var trial = await host.GetAsync("/api/reports/trial-balance?format=json");
        Assert.Contains(localYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
            trial.GetProperty("report").GetProperty("periodLabel").GetString());
    }

    [Theory]
    [MemberData(nameof(LocalYearAt))]
    public async Task Vendors_default_the_1099_and_contract_labor_year_to_the_local_year(int utcHour, int localYear)
    {
        await using var host = await TestHost.OpenFreshAsync(_root, ClockAtUtcHour(utcHour));

        Assert.Equal(localYear, (await host.GetAsync("/api/vendors/1099")).GetProperty("year").GetInt32());
        Assert.Equal(localYear, (await host.GetAsync("/api/vendors/contract-labor")).GetProperty("year").GetInt32());
    }

    [Theory]
    [MemberData(nameof(LocalYearAt))]
    public async Task Tax_payments_default_the_year_to_the_local_year(int utcHour, int localYear)
    {
        await using var host = await TestHost.OpenFreshAsync(_root, ClockAtUtcHour(utcHour));
        // The route needs books, but the year comes from the query or the clock, never from the book.
        await host.PostAsync("/api/books/setup", new { kind = "sole-proprietor" });

        Assert.Equal(localYear, (await host.GetAsync("/api/tax-payments")).GetProperty("taxYear").GetInt32());
    }

    [Theory]
    [MemberData(nameof(LocalYearAt))]
    public async Task Mileage_defaults_to_the_local_year_when_there_are_no_trips(int utcHour, int localYear)
    {
        await using var host = await TestHost.OpenFreshAsync(_root, ClockAtUtcHour(utcHour));

        Assert.Equal(localYear, (await host.GetAsync("/api/mileage")).GetProperty("year").GetInt32());
    }

    [Theory]
    [MemberData(nameof(LocalYearAt))]
    public async Task Recurring_uses_the_local_today_for_late_days_and_for_a_skip_without_a_due_date(int utcHour, int localYear)
    {
        var clock = ClockAtUtcHour(utcHour);
        await using var host = await TestHost.OpenFreshAsync(_root, clock);
        await host.PostAsync("/api/books/setup", new { kind = "sole-proprietor" });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        var checking = await AccountAsync(host, "1000");
        var rent = await AccountAsync(host, "5700");

        // Monthly from Dec 31: the one due date is the local today at 11:30 PM and yesterday at 12:30 AM.
        var created = await host.PostAsync("/api/recurring", new
        {
            payee = "Example Landlord", moneyIn = false, amount = 10m,
            categoryAccountId = rent, moneyAccountId = checking, frequency = "monthly", firstDate = "2026-12-31",
        });
        var id = created.GetProperty("id").GetGuid();

        // Overview (RecurringUseCases.GetOverviewAsync): days late counted from the local today.
        var due = (await host.GetAsync("/api/recurring")).GetProperty("due").EnumerateArray().Single();
        var expectedDaysLate = utcHour == 5 ? 0 : 1;
        Assert.Equal(expectedDaysLate, due.GetProperty("daysLate").GetInt32());

        // Skip with a period key that matches no due date falls back to the local today (SkipAsync).
        var skipped = await host.PostAsync($"/api/recurring/{id}/skip", new { periodKey = "not-a-period" });
        Assert.Equal(utcHour == 5 ? "2026-12-31" : "2027-01-01", skipped.GetProperty("dueDate").GetString());
        Assert.Equal(localYear, DateOnly.ParseExact(skipped.GetProperty("dueDate").GetString()!, "yyyy-MM-dd").Year);
    }

    [Fact]
    public async Task The_1099_summary_is_generated_on_the_local_date()
    {
        var clock = ClockAtUtcHour(5);

        var summary = await new Get1099Summary(new NoVendors(), new InMemoryLedgerStore(), new NoVendorPayments(),
                new PinnedTaxMaps(), clock)
            .HandleAsync(2026);

        Assert.Equal(new DateOnly(2026, 12, 31), summary.GeneratedOn);
    }

    private static async Task<Guid> AccountAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private sealed class NoVendors : Application.Vendors.IVendorStore
    {
        public Task<IReadOnlyList<Vendor>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Vendor>>(Array.Empty<Vendor>());
        public Task<Vendor?> FindAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<Vendor?>(null);
        public Task AddAsync(Vendor vendor, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoVendorPayments : Application.Vendors.IVendorPaymentStore
    {
        public Task<VendorPayment?> FindByEntryAsync(Guid entryId, CancellationToken ct = default)
            => Task.FromResult<VendorPayment?>(null);
        public Task<IReadOnlyList<VendorPayment>> ListByVendorAsync(Guid vendorId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<VendorPayment>>(Array.Empty<VendorPayment>());
        public Task<IReadOnlyList<VendorPayment>> ListAllAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<VendorPayment>>(Array.Empty<VendorPayment>());
        public Task AddAsync(VendorPayment payment, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(VendorPayment payment, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class PinnedTaxMaps : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(chart, taxYear, new List<string>(), new HashSet<string>(),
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
