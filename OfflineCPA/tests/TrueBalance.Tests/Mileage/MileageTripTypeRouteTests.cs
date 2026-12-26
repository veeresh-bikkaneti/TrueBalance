using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Mileage;

/// <summary>TD-046, through the real HTTP host: only Business trips count as business miles, priced by rate window.</summary>
public sealed class MileageTripTypeRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-mileage-type", Guid.NewGuid().ToString("N"));

    public MileageTripTypeRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static object Trip(string date, decimal miles, string? tripType) => new
    {
        date, purpose = "Sample errand", miles, startOdometer = 0m, endOdometer = 0m,
        destination = "Sample supplier", startingPoint = "Shop", vehicle = "Van 1", tripType,
    };

    [Fact]
    public async Task Only_business_trips_count_and_each_rate_window_is_priced_by_trip_date()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await host.PostAsync("/api/mileage", Trip("2026-06-30", 100m, null));
        await host.PostAsync("/api/mileage", Trip("2026-07-01", 10m, "Business"));
        var id = (await host.PostAsync("/api/mileage", Trip("2026-07-02", 7m, "Commuting"))).GetProperty("id").GetGuid();
        await host.PostAsync("/api/mileage", Trip("2026-07-03", 3m, "Personal"));

        var log = await host.GetAsync("/api/mileage?year=2026");

        Assert.Equal(110m, log.GetProperty("totalBusinessMiles").GetDecimal());
        Assert.Equal(120m, log.GetProperty("totalMiles").GetDecimal());
        var windows = log.GetProperty("windows").EnumerateArray().ToList();
        Assert.Equal([72.50m, 7.60m], windows.Select(w => w.GetProperty("amount").GetDecimal()));
        Assert.Equal(80.10m, log.GetProperty("mileageAmount").GetDecimal());

        // An edit that sends no trip type keeps the saved one.
        await host.PutResponseAsync($"/api/mileage/{id}", Trip("2026-07-02", 8m, null));
        var after = await host.GetAsync("/api/mileage?year=2026");
        Assert.Equal("Commuting", after.GetProperty("trips").EnumerateArray()
            .Single(t => t.GetProperty("id").GetGuid() == id).GetProperty("tripType").GetString());
    }
}
