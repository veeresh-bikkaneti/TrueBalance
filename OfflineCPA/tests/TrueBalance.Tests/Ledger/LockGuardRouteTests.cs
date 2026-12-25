using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-177 / BG-178 round 3, through the real HTTP host from fresh seeded books: once a year is
/// locked, the writes that would move it are refused with a visible error — adding a paper
/// (BG-177) and posting opening balances (BG-178).
/// </summary>
public sealed class LockGuardRouteTests : IDisposable
{
    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-lock-guard", Guid.NewGuid().ToString("N"));

    public LockGuardRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_locked_year_reports_when_each_period_was_locked()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var close = await host.PostResponseAsync("/api/ledger/years/2026/close", new { });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var periods = (await host.GetAsync("/api/ledger/periods")).EnumerateArray().ToList();

        Assert.Equal(12, periods.Count);
        Assert.All(periods, p => Assert.Equal(System.Text.Json.JsonValueKind.String, p.GetProperty("lockedAtUtc").ValueKind));
    }

    [Fact]
    public async Task Paper_add_refused_after_year_locked()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        // A paper taken all the way to the Add step, so the refusal can only come from the lock.
        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 },
            },
            options = (object?)null,
        });

        // Lock the year; the unimported paper is left out on purpose for the close.
        var close = await host.PostResponseAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = true });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var add = await host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });

        Assert.Equal(HttpStatusCode.BadRequest, add.StatusCode);
        var body = await TestHost.BodyAsync(add);
        Assert.Contains("locked", body, StringComparison.OrdinalIgnoreCase);

        // Nothing was staged.
        var imports = await host.GetAsync("/api/imports");
        Assert.Empty(imports.EnumerateArray());
    }

    [Fact]
    public async Task Opening_balance_refused_after_year_locked()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var equity = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "3000")
            .GetProperty("accountId").GetGuid();

        var close = await host.PostResponseAsync("/api/ledger/years/2026/close", new { });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var opening = await host.PostResponseAsync("/api/ledger/opening-balances", new
        {
            lines = new[]
            {
                new { accountId = bank, amount = 100.00m },
                new { accountId = equity, amount = -100.00m },
            },
        });

        Assert.Equal(HttpStatusCode.BadRequest, opening.StatusCode);
        var body = await TestHost.BodyAsync(opening);
        Assert.Contains("locked", body, StringComparison.OrdinalIgnoreCase);

        // No opening entry was posted.
        var current = await host.GetAsync("/api/ledger/opening-balances");
        Assert.Empty(current.GetProperty("lines").EnumerateArray());
    }
}
