using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests;

/// <summary>Blind-QA findings, driven through the same HTTP routes and startup wiring the desktop app uses.</summary>
public sealed class W3bSweepRouteTests : IDisposable
{
    private const string Marked = """
        Posted Date,Details,Amount,Dr/Cr,Running Balance
        05/03/2026,Sample Client payment,500.00,CR,1500.00
        06/03/2026,Office supplies,40.00,DR,1460.00
        07/03/2026,Internet bill,60.00,DR,1400.00
        """;

    private readonly string _root = Directory.CreateTempSubdirectory("tb-w3b-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static object Map() => new Dictionary<string, object>
    {
        ["date"] = new { column = 0 }, ["description"] = new { column = 1 },
        ["amount"] = new { column = 2 }, ["balance"] = new { column = 4 }
    };

    private static async Task<JsonElement> SaveTemplateAsync(TestHost host, Guid paper, string dateStyle)
    {
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Sample Bank",
            fieldMap = Map(),
            options = new { dateStyle, amountLayout = "Signed", debitsCarryMinus = false, balanceMeaning = "FromAccountType" }
        });
        return (await host.GetAsync("/api/templates")).EnumerateArray().Single();
    }

    [Fact]
    public async Task A_DR_marked_line_is_money_out_on_the_paper_screen()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(Marked, "marked.csv");
        await SaveTemplateAsync(host, paper, "dd/MM/yyyy");

        var review = (await host.GetAsync($"/api/papers/{paper}/review")).GetRawText();

        Assert.Contains("-40", review);
        Assert.Contains("-60", review);
    }

    [Fact]
    public async Task A_corrected_template_keeps_its_date_style_and_layout_when_read_back()
    {
        await using var again = await TestHost.OpenAsync(_root);
        var paper = await again.UploadAsync(Marked, "marked.csv");
        var templateId = (await SaveTemplateAsync(again, paper, "dd/MM/yyyy")).GetProperty("id").GetGuid();
        await again.PutAsync($"/api/templates/{templateId}", new
        {
            fieldMap = Map(),
            options = new { dateStyle = "dd/MM/yyyy", amountLayout = "Indicator", debitsCarryMinus = false, balanceMeaning = "FromAccountType" }
        });
        var options = (await again.GetAsync($"/api/templates/{templateId}")).GetProperty("options").GetRawText();

        Assert.Contains("dd/MM/yyyy", options);
        Assert.Contains("Indicator", options);
    }
}
