using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-170 round 3, through the real HTTP host from fresh seeded books: GET /api/ledger/accounts
/// carries the account kind on every row so the screens can filter bank and card accounts
/// (filterBankOrCardAccounts reads accountKind). The seeded sole-proprietor chart marks 1000
/// as a bank and 2300 as a credit card; expense accounts carry no kind.
/// </summary>
public sealed class AccountKindRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-account-kind", Guid.NewGuid().ToString("N"));

    public AccountKindRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Accounts_route_carries_kind_and_bank_accounts_read_bank()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var rows = accounts.EnumerateArray().ToList();
        Assert.NotEmpty(rows);

        // Every row answers the field — null when the chart set no kind — never a missing property.
        Assert.All(rows, r => Assert.True(r.TryGetProperty("accountKind", out _),
            $"accountKind missing on account {r.GetProperty("code").GetString()}"));

        var bank = rows.Single(r => r.GetProperty("code").GetString() == "1000");
        Assert.Equal("bank", bank.GetProperty("accountKind").GetString());

        var creditCard = rows.Single(r => r.GetProperty("code").GetString() == "2300");
        Assert.Equal("creditCard", creditCard.GetProperty("accountKind").GetString());

        // Expense accounts carry no kind: the picker must not treat them as bank or card.
        var expenseRows = rows.Where(r => r.GetProperty("type").GetString() == "expense").ToList();
        Assert.NotEmpty(expenseRows);
        Assert.All(expenseRows, r => Assert.Equal(JsonValueKind.Null, r.GetProperty("accountKind").ValueKind));
    }
}
