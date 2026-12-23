using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-245 through the real HTTP host: the amount layout a template stores is the layout the
/// person picked. A layout saved as its map-screen label still takes effect at Add, and an
/// unknown layout is refused at the save with a plain sentence instead of silently reading Signed.
/// </summary>
public sealed class AmountLayoutRouteTests : IDisposable
{
    // Every amount positive, no signs anywhere: the column only reads right under the picked layout.
    private const string UnsignedCsv = """
        Date,Description,Amount
        01/02/2026,Coffee shop,4.50
        01/05/2026,Client payment,200.00
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-amount-layout",
        Guid.NewGuid().ToString("N"));

    public AmountLayoutRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static object Options(string amountLayout) => new
    {
        dateStyle = "MM/dd/yyyy",
        amountLayout,
        debitsCarryMinus = false,
        moneyInMarker = (string?)null,
        moneyOutMarker = (string?)null,
        balanceMeaning = "FromAccountType"
    };

    private static async Task<Guid> SaveTemplateAsync(TestHost host, Guid paper, string amountLayout)
    {
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 }
            },
            options = Options(amountLayout)
        });
        return paper;
    }

    private static async Task<decimal[]> StagedAmountsAsync(TestHost host, Guid paper)
    {
        var bank = await host.FirstAccountAsync("asset");
        var added = await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });
        var batchId = added.GetProperty("batchId").GetGuid();
        var rows = await host.GetAsync($"/api/imports/{batchId}/rows");
        return rows.EnumerateArray()
            .OrderBy(e => e.GetProperty("row").GetProperty("rowNumber").GetInt32())
            .Select(e => e.GetProperty("row").GetProperty("amount").GetDecimal())
            .ToArray();
    }

    [Fact]
    public async Task A_layout_saved_as_its_map_screen_label_still_takes_effect_at_add()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(UnsignedCsv, "unsigned.csv");
        await SaveTemplateAsync(host, paper, "One signed amount, signs swapped");

        Assert.Equal(new[] { -4.50m, -200.00m }, await StagedAmountsAsync(host, paper));
    }

    [Fact]
    public async Task The_code_name_takes_effect_at_add()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(UnsignedCsv, "unsigned.csv");
        await SaveTemplateAsync(host, paper, "SignedReversed");

        Assert.Equal(new[] { -4.50m, -200.00m }, await StagedAmountsAsync(host, paper));
    }

    [Fact]
    public async Task An_unknown_layout_is_refused_at_the_save_with_a_plain_sentence()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(UnsignedCsv, "unsigned.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });

        var refused = await host.PostResponseAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 }
            },
            options = Options("banana")
        });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("That amount layout is not supported.",
            await TestHost.BodyAsync(refused), StringComparison.Ordinal);
        // Nothing was saved: no template exists for the paper to match.
        Assert.Empty((await host.GetAsync("/api/templates")).EnumerateArray());
    }
}
