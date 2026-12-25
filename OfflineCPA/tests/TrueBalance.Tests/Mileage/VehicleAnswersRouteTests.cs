using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Mileage;

/// <summary>TD-083, through the real HTTP host: Schedule C Part IV answers are saved per year and miles come from the trip log.</summary>
public sealed class VehicleAnswersRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-vehicle", Guid.NewGuid().ToString("N"));

    public VehicleAnswersRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static object Trip(string date, decimal miles, string tripType) => new
    {
        date, purpose = "Sample errand", miles, startOdometer = 0m, endOdometer = 0m,
        destination = "Sample supplier", startingPoint = "Shop", vehicle = "Van 1", tripType,
    };

    [Fact]
    public async Task Part_four_answers_are_saved_and_line_44_comes_from_the_log()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await host.PostAsync("/api/mileage", Trip("2026-03-01", 20m, "Business"));
        await host.PostAsync("/api/mileage", Trip("2026-03-02", 5m, "Commuting"));
        await host.PostAsync("/api/mileage", Trip("2026-03-03", 2m, "Personal"));

        var saved = await host.PutResponseAsync("/api/mileage/vehicle?year=2026", new
        {
            placedInService = "2026-01-15", personalUse = true, otherVehicle = false,
            evidence = true, writtenEvidence = (bool?)null,
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var info = await host.GetAsync("/api/mileage/vehicle?year=2026");
        Assert.Equal("2026-01-15", info.GetProperty("placedInService").GetString());
        Assert.Equal(20m, info.GetProperty("businessMiles").GetDecimal());
        Assert.Equal(5m, info.GetProperty("commutingMiles").GetDecimal());
        Assert.Equal(2m, info.GetProperty("otherMiles").GetDecimal());
        Assert.Equal(27m, info.GetProperty("totalMiles").GetDecimal());
        Assert.True(info.GetProperty("personalUse").GetBoolean());
        Assert.False(info.GetProperty("otherVehicle").GetBoolean());
        Assert.Equal("Van 1", Assert.Single(info.GetProperty("vehicles").EnumerateArray()).GetString());
    }
}
