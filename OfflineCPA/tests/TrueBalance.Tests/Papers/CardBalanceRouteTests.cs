using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-159 round 3, through the real HTTP host from fresh seeded books: a consistent card CSV
/// (charges and payments, rising balance column — the card-jan-2026.csv shape) must not draw a
/// false "Balance adds up" warning at review. A card balance runs opposite to a bank balance, so
/// the check waits for the account, then passes on the card.
/// </summary>
public sealed class CardBalanceRouteTests : IDisposable
{
    private const string CardCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Charge,-50.00,450.00
        01/05/2026,Payment,200.00,250.00
        01/10/2026,Charge,-25.00,275.00
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-card-balance", Guid.NewGuid().ToString("N"));

    public CardBalanceRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Card_csv_with_rising_balance_gives_no_false_warning()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var paper = await host.UploadAsync(CardCsv, "card-jan-2026.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Card layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 },
                ["balance"] = new { column = 3 },
            },
            options = (object?)null,
        });

        // The balance check runs at review, before the bank pick, so the account kind is not
        // known yet: this could be a swapped bank file, so it is not checked and never a warning.
        var review = await host.GetAsync($"/api/papers/{paper}/review");
        var checks = review.GetProperty("checks").EnumerateArray().ToList();
        var balance = checks.Single(c => c.GetProperty("title").GetString() == "Balance adds up");

        Assert.Equal("notChecked", balance.GetProperty("status").GetString());
        var card = await host.FirstAccountAsync("liability");
        Assert.Equal("passed", (await host.GetAsync($"/api/papers/{paper}/review?bankAccountId={card}")).GetProperty("checks")
            .EnumerateArray().Single(c => c.GetProperty("title").GetString() == "Balance adds up").GetProperty("status").GetString());
        Assert.DoesNotContain(checks, c =>
            c.GetProperty("title").GetString() == "Balance adds up"
            && c.GetProperty("status").GetString() == "warning");
    }

    [Fact]
    public async Task No_confirmed_balance_column_is_not_checked_never_passed()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var paper = await host.UploadAsync("Date,Memo,Value,Total\n01/02/2026,Charge,-50.00,450.00\n", "total.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Total layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 },
            },
            options = (object?)null,
        });

        var review = await host.GetAsync($"/api/papers/{paper}/review");
        var balance = review.GetProperty("checks").EnumerateArray()
            .Single(c => c.GetProperty("title").GetString() == "Balance adds up");

        Assert.Equal("notChecked", balance.GetProperty("status").GetString());
    }
}
