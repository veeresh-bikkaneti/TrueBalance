using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Vendors;

/// <summary>TD-181 follow-up: a W-9 typed by hand gives only the last four digits, through the real HTTP host.</summary>
public sealed class VendorLastFourTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-lastfour", Guid.NewGuid().ToString("N"));

    public VendorLastFourTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Typed_last_four_is_saved_with_the_vendor()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var row = await host.PostAsync("/api/vendors",
            new { name = "Sample Supply Co", issue1099 = true, taxIdType = "ssn", taxIdLastFour = "6789" });

        Assert.Equal("6789", row.GetProperty("taxIdLastFour").GetString());
    }

    [Fact]
    public async Task A_full_nine_digit_number_typed_as_the_last_four_is_rejected()
    {
        await using var host = await TestHost.OpenAsync(_root);

        await Assert.ThrowsAnyAsync<Exception>(() => host.PostAsync("/api/vendors",
            new { name = "Sample Supply Co", issue1099 = true, taxIdType = "ssn", taxIdLastFour = "123456789" }));
        Assert.Empty((await host.GetAsync("/api/vendors")).GetProperty("vendors").EnumerateArray());
    }

    [Fact]
    public async Task Replacing_a_tax_id_with_only_the_last_four_saves_just_the_four()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var created = await host.PostAsync("/api/vendors",
            new { name = "Sample Supply Co", issue1099 = true, taxIdType = "ssn", taxIdLastFour = "6789" });

        var row = await host.PutAsync($"/api/vendors/{created.GetProperty("id").GetString()}/tax-id",
            new { taxIdType = "ein", taxId = (string?)null, taxIdLastFour = "4821" });

        Assert.Equal("ein", row.GetProperty("taxIdType").GetString());
        Assert.Equal("4821", row.GetProperty("taxIdLastFour").GetString());
    }
}
