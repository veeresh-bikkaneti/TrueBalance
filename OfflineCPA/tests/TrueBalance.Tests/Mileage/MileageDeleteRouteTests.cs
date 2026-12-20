using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Mileage;

/// <summary>
/// BG-187 round 3, through the real HTTP host from fresh seeded books: a mileage trip can be
/// deleted in an unlocked year and the delete is audit-logged; once the year is locked the delete
/// is refused with a visible error and the trip stays.
/// </summary>
public sealed class MileageDeleteRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-mileage-delete", Guid.NewGuid().ToString("N"));

    public MileageDeleteRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static async Task<Guid> AddTripAsync(TestHost host, string date, string purpose)
    {
        var response = await host.PostAsync("/api/mileage", new
        {
            date,
            purpose,
            miles = 12.5m,
            startOdometer = 100m,
            endOdometer = 112.5m,
            destination = "Client",
            startingPoint = "Home",
            vehicle = "Truck",
        });
        return response.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Mileage_trip_delete_in_unlocked_year_succeeds_and_is_audited()
    {
        await using var host = await TestHost.OpenAsync(_root);

        // Add and delete a trip in the unlocked year.
        var first = await AddTripAsync(host, "2026-03-05", "Client visit");
        var log = await host.GetAsync("/api/mileage?year=2026");
        Assert.Contains(log.GetProperty("trips").EnumerateArray(), t => t.GetProperty("id").GetGuid() == first);

        var delete = await host.DeleteResponseAsync($"/api/mileage/{first}");
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);

        var after = await host.GetAsync("/api/mileage?year=2026");
        Assert.DoesNotContain(after.GetProperty("trips").EnumerateArray(), t => t.GetProperty("id").GetGuid() == first);

        // The delete left an audit row.
        var audit = await host.GetAsync("/api/ledger/audit");
        Assert.Contains(audit.EnumerateArray(), r =>
            (r.GetProperty("details").GetString() ?? string.Empty).Contains("deleted", StringComparison.OrdinalIgnoreCase));

        // Once the year is locked, deleting another trip is refused and the trip stays.
        var second = await AddTripAsync(host, "2026-04-10", "Supplier run");
        var close = await host.PostResponseAsync("/api/ledger/years/2026/close", new { });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var refused = await host.DeleteResponseAsync($"/api/mileage/{second}");
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await TestHost.BodyAsync(refused);
        Assert.Contains("locked", body, StringComparison.OrdinalIgnoreCase);

        var final = await host.GetAsync("/api/mileage?year=2026");
        Assert.Contains(final.GetProperty("trips").EnumerateArray(), t => t.GetProperty("id").GetGuid() == second);
    }
}
