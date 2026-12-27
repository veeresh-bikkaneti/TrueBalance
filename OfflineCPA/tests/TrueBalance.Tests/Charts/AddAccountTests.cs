using Application.Charts;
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
        public Task SetKindAsync(Guid accountId, AccountKind kind, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class Books : IBookSettingsStore, ITaxMapCatalog
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<BookSettings?>(new BookSettings { Chart = "household", TaxYear = 2026 });
        public Task SaveAsync(BookSettings settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public int LatestYear(string chart) => 2026;
        public IReadOnlyList<int> YearsFor(string chart) => [2026];
        public decimal Form1099Threshold(int taxYear) => throw new NotSupportedException();
        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl) => throw new NotSupportedException();
        public TaxMap Find(string chart, int taxYear) =>
            new(chart, taxYear, new List<string> { "A-1" }, new HashSet<string> { "A-1" }, new Dictionary<string, string>(), new Dictionary<string, string>());
    }

    private static AddAccount Sut(Chart chart) => new(chart, new MaskingPiiMasker(), new GetActiveTaxMap(new Books(), new Books()));

    [Fact]
    public async Task Takes_an_expense_with_a_line_from_the_map()
    {
        var chart = new Chart();
        await Sut(chart).HandleAsync(new("6000", "Supplies", "Expense", "A-1"));
        Assert.Equal("A-1", chart.Accounts[^1].TaxLineId);
    }

    [Fact]
    public async Task Adds_a_trimmed_account()
    {
        var chart = new Chart();
        var added = await Sut(chart).HandleAsync(new(" 1020 ", " Savings ", "Asset", ""));
        Assert.Equal(("1020", "Savings", AccountType.Asset), (added.Code, added.Name, added.Type));
        Assert.Null(chart.Accounts[^1].TaxLineId);
    }

    // BG-235: the Ledger screen posts the type camelCase ("asset"), so the name is accepted
    // in any case; a value that is not a type name at all is still refused below.
    [Theory]
    [InlineData("asset", AccountType.Asset)]
    [InlineData("ASSET", AccountType.Asset)]
    [InlineData("Liability", AccountType.Liability)]
    [InlineData("equity", AccountType.Equity)]
    public async Task Accepts_the_type_name_in_any_case(string type, AccountType expected)
    {
        var chart = new Chart();
        var added = await Sut(chart).HandleAsync(new("1020", "Savings", type, ""));
        Assert.Equal(expected, added.Type);
    }

    [Fact]
    public async Task Accepts_a_camel_case_expense_with_its_tax_line()
    {
        var chart = new Chart();
        var added = await Sut(chart).HandleAsync(new("6000", "Supplies", "expense", "A-1"));
        Assert.Equal(AccountType.Expense, added.Type);
        Assert.Equal("A-1", chart.Accounts[^1].TaxLineId);
    }

    [Theory]
    [InlineData("1010", "Savings", "Asset", null)]
    [InlineData("1020", "checking", "Asset", null)]
    [InlineData("1020", " =SUM(A1)", "Asset", null)]
    [InlineData("1020", "Savings", "Asset", "@line")]
    [InlineData("10a0", "Savings", "Asset", null)]
    [InlineData("1020", "Savings", "7", null)]
    [InlineData("1020", "Savings", "0", null)]
    [InlineData("1020", "Savings", "money", null)]
    [InlineData("1020", "  ", "Asset", null)]
    [InlineData("6000", "Supplies", "Expense", null)]
    [InlineData("4000", "Sales", "Revenue", "A-9")]
    public async Task Refuses_and_writes_nothing(string code, string name, string type, string? taxLine)
    {
        var chart = new Chart();
        await Assert.ThrowsAsync<LedgerRuleException>(
            () => Sut(chart).HandleAsync(new(code, name, type, taxLine)));
        Assert.Single(chart.Accounts);
    }
}
