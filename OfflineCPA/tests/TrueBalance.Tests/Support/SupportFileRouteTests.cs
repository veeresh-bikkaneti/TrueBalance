using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Support;

/// <summary>
/// The support file through the real routes: an error whose message holds synthetic personal
/// values goes through the production exception handling, then the saved file is read back.
/// </summary>
public sealed class SupportFileRouteTests : IDisposable
{
    private const string Name = "Test Person Placeholder";
    private const string Vendor = "Example Vendor Supply";
    private const string Amount = "1234.56";
    private const string Account = "000123456789";
    private const string TaxId = "12-3456789";

    private readonly string _root = Directory.CreateTempSubdirectory("tb-support").FullName;

    [Fact]
    public async Task The_saved_file_holds_the_allowlisted_fields_and_none_of_the_seeded_values()
    {
        await using var host = await TestHost.OpenAsync(_root, app => app.MapPost("/api/test/boom", IResult () =>
        {
            var inner = new FormatException($"{Name} {Amount} {Account}");
            inner.Data["tax"] = TaxId;
            throw new InvalidOperationException($"{Vendor} paid {Name} {Amount}, account {Account}, id {TaxId}", inner);
        }));
        Assert.Equal(System.Net.HttpStatusCode.InternalServerError, (await host.PostRawAsync("/api/test/boom")).StatusCode);

        var saved = await host.PostAsync("/api/support/file");
        var path = saved.GetProperty("path").GetString()!;
        var text = await File.ReadAllTextAsync(path);

        Assert.Equal("support", Path.GetFileName(Path.GetDirectoryName(path)));
        foreach (var seed in new[] { Name, Vendor, Amount, Account, TaxId })
        {
            Assert.DoesNotContain(seed, text);
        }

        Assert.DoesNotContain(".cs", text);
        Assert.DoesNotContain(_root, text);
        Assert.Matches(@"App version: \d+\.\d+\.\d+", text);
        Assert.Contains("Operating system: " + Environment.OSVersion.VersionString, text);
        Assert.Matches(@"Books schema: \d{14}_\w+", text);
        Assert.True(text.Contains("System.InvalidOperationException <- System.FormatException"), text);
        Assert.True(text.Contains(" at " + nameof(TrueBalance)) || text.Contains(nameof(SupportFileRouteTests)), text);
    }

    [Fact]
    public async Task A_fresh_data_folder_with_no_books_still_saves_a_file()
    {
        await using var host = await TestHost.OpenFreshAsync(_root);

        var saved = await host.PostAsync("/api/support/file");
        var text = await File.ReadAllTextAsync(saved.GetProperty("path").GetString()!);

        Assert.Contains("none recorded", text);
        Assert.Contains("Books schema: ", text);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
