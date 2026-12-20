using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-188 round 3, through the real HTTP host from fresh seeded books: the register's running
/// balance is computed in posting order (date, then the order entries were created), so a
/// same-date journal entry and its reversal show correct intermediate balances whatever display
/// sort the screen applies afterwards. The route answers rows in posting order (it takes from/to,
/// no sort parameter); the old bug ordered same-date lines by random entry id and produced wrong
/// intermediates (the -$5.00 style errors).
/// </summary>
public sealed class RunningBalanceRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-running-balance", Guid.NewGuid().ToString("N"));

    public RunningBalanceRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Same_date_je_and_reversal_running_balance_correct_newest_first()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var revenue = accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == "revenue")
            .GetProperty("accountId").GetGuid();

        // The original entry, posted.
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "Same date original",
            lines = new[]
            {
                new { accountId = bank, amount = 100.00m },
                new { accountId = revenue, amount = -100.00m },
            },
        });
        var originalId = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{originalId}/post");

        // Let the clock move so the reversal is unambiguously the later posting.
        await Task.Delay(80);

        // The reversal, dated the same day.
        await host.PostAsync($"/api/ledger/entries/{originalId}/reverse",
            new { reversalDate = "2026-01-15", memo = "Same date reversal" });

        var register = await host.GetAsync($"/api/ledger/accounts/{bank}/register");
        var rows = register.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);

        // Posting order: the original first, then the reversal — never the random entry-id order.
        Assert.Equal("Same date original", rows[0].GetProperty("memo").GetString());
        Assert.Equal(100.00m, rows[0].GetProperty("debit").GetDecimal());
        Assert.Equal(100.00m, rows[0].GetProperty("balance").GetDecimal());
        Assert.Equal("Same date reversal", rows[1].GetProperty("memo").GetString());
        Assert.Equal(100.00m, rows[1].GetProperty("credit").GetDecimal());
        Assert.Equal(originalId, rows[1].GetProperty("reversesEntryId").GetGuid());

        // Every intermediate running balance equals the cumulative sum in posting order.
        var expected = 0m;
        foreach (var row in rows)
        {
            expected += row.GetProperty("debit").ValueKind == System.Text.Json.JsonValueKind.Number
                ? row.GetProperty("debit").GetDecimal()
                : -row.GetProperty("credit").GetDecimal();
            Assert.Equal(expected, row.GetProperty("balance").GetDecimal());
        }
        Assert.Equal(0.00m, expected);
    }
}
