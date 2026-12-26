using Application.Reports;
using Domain.Entities;

namespace TrueBalance.Tests.Reports;

public sealed class ParkingAccountTests
{
    [Theory]
    [InlineData("5210", "Parking and Tolls", true)]
    [InlineData("5210", "Truck fuel", false)]
    public void Only_the_parking_account_is_added_on_top_of_mileage(string code, string name, bool expected) =>
        Assert.Equal(expected, BuildReport.IsParkingAndTolls(new Account { Code = code, Name = name }));
}
