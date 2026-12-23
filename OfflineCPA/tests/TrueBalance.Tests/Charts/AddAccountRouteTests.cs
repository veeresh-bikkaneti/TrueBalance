using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Charts;

/// <summary>
/// BG-235 round 13, through the real HTTP host from fresh books: the Ledger screen's Add
/// account tab posts the type camelCase ("asset"), and the backend refused every save with
/// "Pick an account type." because its check was case-sensitive against PascalCase enum
/// names. These tests post the exact body the screen sends. Backend tests only ever passed
/// PascalCase and the screen test mocks fetch, so CI stayed green while the wire failed.
/// </summary>
public sealed class AddAccountRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-add-account-route", Guid.NewGuid().ToString("N"));

    public AddAccountRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Add_account_accepts_the_camel_case_type_the_screen_posts()
    {
        await using var host = await TestHost.OpenAsync(_root);

        // The exact body LedgerScreen's Add account tab sends: { code, name, type, taxLineId }.
        var added = await host.PostAsync("/api/ledger/accounts", new
        {
            code = "1020",
            name = "Fake Savings",
            type = "asset",
            taxLineId = "",
        });

        Assert.Equal("1020", added.GetProperty("code").GetString());
        Assert.Equal("Fake Savings", added.GetProperty("name").GetString());
        Assert.Equal("asset", added.GetProperty("type").GetString());

        var accounts = await host.GetAsync("/api/ledger/accounts");
        Assert.Contains(accounts.EnumerateArray(), a => a.GetProperty("code").GetString() == "1020");
    }

    [Fact]
    public async Task Add_account_accepts_a_camel_case_expense_with_a_real_tax_line()
    {
        await using var host = await TestHost.OpenAsync(_root);

        // The screen picks the tax line from this same list when the type is income or expense.
        var taxLines = await host.GetAsync("/api/ledger/tax-lines");
        var line = taxLines.EnumerateArray().First().GetProperty("id").GetString();

        var added = await host.PostAsync("/api/ledger/accounts", new
        {
            code = "6999",
            name = "Fake Supplies",
            type = "expense",
            taxLineId = line,
        });

        Assert.Equal("expense", added.GetProperty("type").GetString());
        var accounts = await host.GetAsync("/api/ledger/accounts");
        Assert.Contains(accounts.EnumerateArray(), a => a.GetProperty("code").GetString() == "6999");
    }

    [Theory]
    [InlineData("money")]
    [InlineData("7")]
    [InlineData("0")]
    public async Task Add_account_still_refuses_a_type_that_is_not_a_name(string type)
    {
        await using var host = await TestHost.OpenAsync(_root);

        var response = await host.PostResponseAsync("/api/ledger/accounts", new
        {
            code = "1020",
            name = "Fake Savings",
            type,
            taxLineId = "",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await TestHost.BodyAsync(response);
        Assert.Contains("Pick an account type.", body);
    }
}
