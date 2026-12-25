using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Mileage;

/// <summary>BG-146, through the real HTTP host: a trip can be changed in an open year, and only there.</summary>
public sealed class MileageEditRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-mileage-edit", Guid.NewGuid().ToString("N"));

    public MileageEditRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static object Trip(string purpose, decimal miles) => new
    {
        date = "2026-03-05", purpose, miles, startOdometer = 0m, endOdometer = 0m,
        destination = "Sample supplier", startingPoint = "Shop", vehicle = "Van 1",
    };

    [Fact]
    public async Task Changing_a_trip_saves_it_audits_it_and_is_refused_after_the_year_is_locked()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var id = (await host.PostAsync("/api/mileage", Trip("Pick up stock", 12.5m))).GetProperty("id").GetGuid();

        var changed = await host.PutResponseAsync($"/api/mileage/{id}", Trip("Deliver stock", 18.4m));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        var trips = (await host.GetAsync("/api/mileage?year=2026")).GetProperty("trips").EnumerateArray().ToList();
        Assert.Equal(id, Assert.Single(trips).GetProperty("id").GetGuid());
        Assert.Equal(18.4m, trips[0].GetProperty("miles").GetDecimal());
        Assert.Equal("Deliver stock", trips[0].GetProperty("purpose").GetString());

        var audit = await host.GetAsync("/api/ledger/audit");
        Assert.Contains(audit.EnumerateArray(), r => r.GetProperty("details").GetString()!.Contains("trip changed"));

        var zero = await host.PutResponseAsync($"/api/mileage/{id}", Trip("Deliver stock", 0m));
        var message = await TestHost.BodyAsync(zero);
        Assert.Contains("Miles must be greater than zero.", message);
        Assert.DoesNotContain("Parameter", message);

        await host.PostResponseAsync("/api/ledger/years/2026/close", new { });
        var refused = await host.PutResponseAsync($"/api/mileage/{id}", Trip("Late change", 20m));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("locked", await TestHost.BodyAsync(refused), StringComparison.OrdinalIgnoreCase);
    }
}
