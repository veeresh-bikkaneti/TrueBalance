using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Vendors;

/// <summary>TD-045, through the real HTTP host on fresh books: only the last four are kept.</summary>
public sealed class VendorTaxIdRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-taxid", Guid.NewGuid().ToString("N"));

    public VendorTaxIdRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Only_the_last_four_are_kept_and_a_same_name_and_last_four_is_a_warning()
    {
        await using var host = await TestHost.OpenAsync(_root);
        Task<System.Text.Json.JsonElement> Add(string name, string type, string id) =>
            host.PostAsync("/api/vendors", new { name, issue1099 = true, taxIdType = type, taxId = id });

        var first = await Add("Sample Supply Co", "ssn", FakePii.SsnFormatted);
        Assert.Equal("6789", first.GetProperty("taxIdLastFour").GetString());
        Assert.Null(first.GetProperty("warning").GetString());

        var other = await Add("Other Supply Co", "ssn", FakePii.SsnFormatted);
        Assert.Null(other.GetProperty("warning").GetString());

        var again = await Add("sample supply co", "ssn", FakePii.SsnBare);
        Assert.Contains("same name and last four", again.GetProperty("warning").GetString()!, StringComparison.Ordinal);
        Assert.Equal(3, (await host.GetAsync("/api/vendors")).GetProperty("vendors").GetArrayLength());

        var columns = await host.WithServicesAsync(services => services.GetRequiredService<OfflineCPADbContext>()
            .Database.SqlQueryRaw<string>("SELECT name AS \"Value\" FROM pragma_table_info('Vendors')").ToListAsync());
        Assert.DoesNotContain("EncryptedTaxId", columns);
        Assert.DoesNotContain("TaxIdFingerprint", columns);
    }
}
