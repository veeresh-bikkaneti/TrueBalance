using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>BG-283 through the real host: a wrong header guess is fixed by the person, and the paper still adds.</summary>
public sealed class HeaderPickRouteTests : IDisposable
{
    private const string WrongGuess = """
        Pretend Bank,of Nowhere,Branch
        Tag,Wofuer,Summe
        01/02/2026,Sample shop,-4.50
        01/05/2026,Client payment,200.00
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-header-pick", Guid.NewGuid().ToString("N"));

    public HeaderPickRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_picked_header_row_is_used_for_the_layout_and_the_add()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "1000").GetProperty("accountId").GetGuid();
        var paper = await host.UploadAsync(WrongGuess, "odd.csv");
        Assert.Equal(0, (await host.GetAsync($"/api/papers/{paper}/preview?rows=12")).GetProperty("headerLine").GetInt32());

        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/header-row", new { line = 1 });

        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=12");
        Assert.Equal(1, preview.GetProperty("headerLine").GetInt32());
        Assert.Equal(new[] { "Tag", "Wofuer", "Summe" }, preview.GetProperty("tables")[0].GetProperty("headers").EnumerateArray().Select(h => h.GetString()));
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake odd layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 }
            },
            options = (object?)null
        });
        Assert.Equal(2, (await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank })).GetProperty("added").GetInt32());

        var late = await host.PostResponseAsync($"/api/papers/{paper}/header-row", new { line = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
    }

    [Fact]
    public async Task A_row_with_one_piece_of_text_or_no_such_row_is_refused()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync("Pretend Bank\n" + WrongGuess.Replace("\r", ""), "odd.csv");
        foreach (var line in new[] { 0, -1, 99 })
            Assert.Equal(HttpStatusCode.BadRequest,
                (await host.PostResponseAsync($"/api/papers/{paper}/header-row", new { line })).StatusCode);
    }
}
