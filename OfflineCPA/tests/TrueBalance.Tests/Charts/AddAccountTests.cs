using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Charts;

public sealed class AddAccountTests
{
    private sealed class Chart : IChartStore
    {
        public List<Account> Accounts { get; } = [new() { Code = "1010", Name = "Checking", Type = AccountType.Asset }];
        public Task<IReadOnlyList<Account>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Account>>(Accounts);
        public Task AddAsync(Account account, CancellationToken ct = default) { Accounts.Add(account); return Task.CompletedTask; }
    }

    [Fact]
    public async Task Adds_a_trimmed_account()
    {
        var chart = new Chart();
        var added = await new AddAccount(chart, new MaskingPiiMasker()).HandleAsync(new(" 1020 ", " Savings ", "Asset", ""));
        Assert.Equal(("1020", "Savings", "Asset"), (added.Code, added.Name, added.Type));
        Assert.Null(chart.Accounts[^1].TaxLineId);
    }

    [Theory]
    [InlineData("1010", "Savings", "Asset", null)]
    [InlineData("1020", "checking", "Asset", null)]
    [InlineData("1020", " =SUM(A1)", "Asset", null)]
    [InlineData("1020", "Savings", "Asset", "@line")]
    [InlineData("10a0", "Savings", "Asset", null)]
    [InlineData("1020", "Savings", "7", null)]
    [InlineData("1020", "  ", "Asset", null)]
    public async Task Refuses_and_writes_nothing(string code, string name, string type, string? taxLine)
    {
        var chart = new Chart();
        await Assert.ThrowsAsync<LedgerRuleException>(
            () => new AddAccount(chart, new MaskingPiiMasker()).HandleAsync(new(code, name, type, taxLine)));
        Assert.Single(chart.Accounts);
    }
}
