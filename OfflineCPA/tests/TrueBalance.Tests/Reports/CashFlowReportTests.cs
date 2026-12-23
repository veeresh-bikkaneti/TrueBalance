using Application.Interfaces;
using Application.Reports;
using Domain.Entities;
using Domain.Enums;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// TD-082: the indirect-method cash-flow report. Sections (net income, working capital,
/// investing, financing) must add up to the actual movement of the cash accounts; when
/// they do not, the difference and a visible error are returned, never hidden. All money
/// math is decimal. Fake accounts and entries only.
/// </summary>
public class CashFlowReportTests
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly From = new(2026, 1, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private static Account Acct(string code, string name, AccountType type, AccountKind? kind = null)
        => new() { Code = code, Name = name, Type = type, Kind = kind };

    private static CashFlowReport UseCase(ILedgerStore store) => new(store, new MaskingPiiMasker());

    private static async Task Post(InMemoryLedgerStore store, Period period, params (Account Account, decimal Amount)[] lines)
    {
        var entry = JournalEntry.CreateDraft(Day, "Fake memo", period,
            lines.Select(l => Posting.Create(l.Account.Id, l.Amount, "Fake memo")).ToList(), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
    }

    [Fact]
    public async Task The_sections_add_up_to_the_actual_cash_movement_and_the_tie_out_passes()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var receivable = Acct("1200", "Fake Receivable", AccountType.Asset, AccountKind.Receivable);
        var equipment = Acct("1500", "Fake Equipment", AccountType.Asset, AccountKind.FixedAsset);
        var loan = Acct("2100", "Fake Loan", AccountType.Liability, AccountKind.Loan);
        var equity = Acct("3300", "Fake Owner Contributions", AccountType.Equity, AccountKind.OwnerContributions);
        var revenue = Acct("4000", "Fake Sales", AccountType.Revenue);
        var supplies = Acct("5000", "Fake Supplies", AccountType.Expense);
        var store = StoreWith(period, new[] { checking, receivable, equipment, loan, equity, revenue, supplies });

        await Post(store, period, (receivable, 500m), (revenue, -500m));      // sale on account
        await Post(store, period, (checking, 500m), (receivable, -500m));    // collect the receivable
        await Post(store, period, (equipment, 1000m), (checking, -1000m));   // buy equipment
        await Post(store, period, (checking, 2000m), (loan, -2000m));        // loan received
        await Post(store, period, (supplies, 200m), (checking, -200m));      // pay an expense
        await Post(store, period, (checking, 300m), (equity, -300m));        // owner contribution

        var result = await UseCase(store).HandleAsync(From, To);

        Assert.Equal(300m, result.NetIncome);               // 500 sales - 200 supplies
        Assert.Equal(0m, result.WorkingCapitalChange);      // receivable up 500, then collected
        Assert.Equal(-1000m, result.InvestingChange);       // equipment purchase is money out
        Assert.Equal(2300m, result.FinancingChange);        // 2000 loan + 300 contribution
        Assert.Equal(1600m, result.NetChangeInCash);        // 300 + 0 - 1000 + 2300
        Assert.Equal(1600m, result.ActualCashChange);      // 500 - 1000 + 2000 - 200 + 300
        Assert.Equal(0m, result.TieOutDifference);
        Assert.True(result.TiesOut);
        Assert.Null(result.TieOutError);
        Assert.Equal(From, result.From);
        Assert.Equal(To, result.To);

        // One line per account that moved, each with its section and its effect on cash.
        Assert.Equal(500m, Assert.Single(result.Lines, l => l.Code == "4000").Amount);
        Assert.Equal(CashFlowReport.SectionOperating, Assert.Single(result.Lines, l => l.Code == "4000").Section);
        Assert.Equal(-200m, Assert.Single(result.Lines, l => l.Code == "5000").Amount);
        Assert.Equal(-1000m, Assert.Single(result.Lines, l => l.Code == "1500").Amount);
        Assert.Equal(CashFlowReport.SectionInvesting, Assert.Single(result.Lines, l => l.Code == "1500").Section);
        Assert.Equal(2000m, Assert.Single(result.Lines, l => l.Code == "2100").Amount);
        Assert.Equal(CashFlowReport.SectionFinancing, Assert.Single(result.Lines, l => l.Code == "2100").Section);
        Assert.Equal(300m, Assert.Single(result.Lines, l => l.Code == "3300").Amount);
        Assert.Equal(1600m, Assert.Single(result.Lines, l => l.Code == "1000").Amount);
        Assert.Equal(CashFlowReport.SectionCash, Assert.Single(result.Lines, l => l.Code == "1000").Section);
        // The receivable moved 500 and -500, netting to zero, so it gets no line.
        Assert.DoesNotContain(result.Lines, l => l.Code == "1200");
    }

    [Fact]
    public async Task An_expense_on_credit_moves_no_cash_and_the_tie_out_still_passes()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var payable = Acct("2000", "Fake Payable", AccountType.Liability, AccountKind.Payable);
        var supplies = Acct("5000", "Fake Supplies", AccountType.Expense);
        var store = StoreWith(period, new[] { checking, payable, supplies });

        // Buy supplies on credit: the expense hits net income, the payable is money not yet paid.
        await Post(store, period, (supplies, 100m), (payable, -100m));

        var result = await UseCase(store).HandleAsync(From, To);

        Assert.Equal(-100m, result.NetIncome);
        Assert.Equal(100m, result.WorkingCapitalChange); // a higher payable is money still in hand
        Assert.Equal(0m, result.NetChangeInCash);
        Assert.Equal(0m, result.ActualCashChange);
        Assert.True(result.TiesOut);
        Assert.Null(result.TieOutError);
    }

    [Fact]
    public async Task A_sale_on_account_is_income_now_and_cash_later()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var receivable = Acct("1200", "Fake Receivable", AccountType.Asset, AccountKind.Receivable);
        var revenue = Acct("4000", "Fake Sales", AccountType.Revenue);
        var store = StoreWith(period, new[] { checking, receivable, revenue });

        await Post(store, period, (receivable, 400m), (revenue, -400m));

        var result = await UseCase(store).HandleAsync(From, To);

        Assert.Equal(400m, result.NetIncome);
        Assert.Equal(-400m, result.WorkingCapitalChange); // money customers owe is not cash yet
        Assert.Equal(0m, result.ActualCashChange);
        Assert.True(result.TiesOut);
    }

    [Fact]
    public async Task A_tie_out_mismatch_returns_a_visible_error_and_never_hides_the_difference()
    {
        // The domain refuses to post an unbalanced entry, so the mismatch arrives the way a
        // broken import would: raw ledger lines that do not sum to zero. A stub store returns
        // them directly; the use case only depends on ILedgerStore.
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var store = new RawLedgerStore(
            new[] { checking },
            new[] { new LedgerLine(Day, Guid.NewGuid(), "Fake memo", checking.Id, 100m) });

        var result = await UseCase(store).HandleAsync(From, To);

        Assert.Equal(0m, result.NetChangeInCash);   // no non-cash section moved
        Assert.Equal(100m, result.ActualCashChange);
        Assert.Equal(-100m, result.TieOutDifference);
        Assert.False(result.TiesOut);
        Assert.NotNull(result.TieOutError);
        var error = result.TieOutError!;
        Assert.Contains("Tie-out failed", error);
        Assert.Contains("0.00", error);
        Assert.Contains("100.00", error);
        Assert.Contains("-100.00", error);
    }

    [Fact]
    public async Task A_line_whose_account_is_not_on_the_chart_is_named_apart_and_never_treated_as_cash()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var store = StoreWith(period, new[] { checking });
        var unknownId = Guid.NewGuid();

        // Balanced entry: debit an account that is not on the chart, credit checking.
        var entry = JournalEntry.CreateDraft(Day, "Fake memo", period,
            new List<Posting> { Posting.Create(unknownId, 50m, "Fake memo"), Posting.Create(checking.Id, -50m, "Fake memo") },
            Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);

        var result = await UseCase(store).HandleAsync(From, To);

        // The unknown debit is an uncategorized asset (working capital), never cash.
        var line = Assert.Single(result.Lines, l => l.Code == string.Empty);
        Assert.Equal("Uncategorized assets", line.Name);
        Assert.Equal(CashFlowReport.SectionWorkingCapital, line.Section);
        Assert.Equal(-50m, line.Amount);
        Assert.Equal(-50m, result.WorkingCapitalChange);
        Assert.Equal(-50m, result.ActualCashChange);
        Assert.True(result.TiesOut);
        Assert.Null(result.TieOutError);
    }

    [Fact]
    public async Task The_cash_rule_uses_the_seeded_kind_first_then_the_code_then_the_name()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var vault = Acct("2000", "Fake Vault", AccountType.Asset, AccountKind.Bank);           // kind wins over code
        var coded = Acct("1050", "Fake Account", AccountType.Asset);                             // code starts with 10
        var savings = Acct("1200", "Fake Savings", AccountType.Asset);                           // name says savings
        var equipment = Acct("1500", "Fake Bank Equipment", AccountType.Asset, AccountKind.FixedAsset); // kind wins over name
        var bankLoan = Acct("2100", "Fake Bank Loan", AccountType.Liability, AccountKind.Loan);  // kind wins over name
        var plainAsset = Acct("1600", "Fake Equipment", AccountType.Asset);                      // asset fallback
        var plainEquity = Acct("3000", "Fake Owner Equity", AccountType.Equity);                // equity fallback
        var store = StoreWith(period, new[] { checking, vault, coded, savings, equipment, bankLoan, plainAsset, plainEquity });

        foreach (var account in new[] { vault, coded, savings, equipment, bankLoan, plainAsset, plainEquity })
            await Post(store, period, (account, 10m), (checking, -10m));

        var result = await UseCase(store).HandleAsync(From, To);

        Assert.Equal(CashFlowReport.SectionCash, Assert.Single(result.Lines, l => l.Code == "2000").Section);
        Assert.Equal(CashFlowReport.SectionCash, Assert.Single(result.Lines, l => l.Code == "1050").Section);
        Assert.Equal(CashFlowReport.SectionCash, Assert.Single(result.Lines, l => l.Code == "1200").Section);
        Assert.Equal(CashFlowReport.SectionInvesting, Assert.Single(result.Lines, l => l.Code == "1500").Section);
        Assert.Equal(CashFlowReport.SectionFinancing, Assert.Single(result.Lines, l => l.Code == "2100").Section);
        Assert.Equal(CashFlowReport.SectionWorkingCapital, Assert.Single(result.Lines, l => l.Code == "1600").Section);
        Assert.Equal(CashFlowReport.SectionFinancing, Assert.Single(result.Lines, l => l.Code == "3000").Section);
        Assert.True(result.TiesOut);
    }

    [Fact]
    public async Task A_reversed_entry_cancels_out_of_every_section()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var revenue = Acct("4000", "Fake Sales", AccountType.Revenue);
        var store = StoreWith(period, new[] { checking, revenue });

        var entry = JournalEntry.CreateDraft(Day, "Fake memo", period,
            new List<Posting> { Posting.Create(checking.Id, 500m, "Fake memo"), Posting.Create(revenue.Id, -500m, "Fake memo") },
            Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
        var reversal = entry.Reverse(period, Day, "Fake reversal", Now);
        await store.AddEntryAsync(reversal);

        var result = await UseCase(store).HandleAsync(From, To);

        Assert.Equal(0m, result.NetIncome);
        Assert.Equal(0m, result.ActualCashChange);
        Assert.Equal(0m, result.NetChangeInCash);
        Assert.True(result.TiesOut);
        Assert.Empty(result.Lines);
    }

    [Fact]
    public async Task Money_math_stays_decimal_to_the_cent()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var revenue = Acct("4000", "Fake Sales", AccountType.Revenue);
        var supplies = Acct("5000", "Fake Supplies", AccountType.Expense);
        var store = StoreWith(period, new[] { checking, revenue, supplies });

        await Post(store, period, (checking, 100.25m), (revenue, -100.25m));
        await Post(store, period, (supplies, 33.10m), (checking, -33.10m));
        await Post(store, period, (checking, 0.10m), (revenue, -0.10m));
        await Post(store, period, (checking, 0.10m), (revenue, -0.10m));
        await Post(store, period, (checking, 0.10m), (revenue, -0.10m));

        var result = await UseCase(store).HandleAsync(From, To);

        Assert.Equal(67.45m, result.NetIncome);        // 100.25 + 0.30 - 33.10, exact decimal math
        Assert.Equal(67.45m, result.ActualCashChange);
        Assert.Equal(67.45m, result.NetChangeInCash);
        Assert.Equal(0m, result.TieOutDifference);
        Assert.True(result.TiesOut);
    }

    [Fact]
    public async Task The_range_must_start_before_it_ends()
    {
        var period = YearPeriod();
        var store = StoreWith(period, new[] { Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank) });

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => UseCase(store).HandleAsync(new DateOnly(2026, 12, 31), new DateOnly(2026, 1, 1)));
    }

    [Fact]
    public async Task Lines_outside_the_range_are_left_out()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, AccountKind.Bank);
        var revenue = Acct("4000", "Fake Sales", AccountType.Revenue);
        var store = StoreWith(period, new[] { checking, revenue });

        await Post(store, period, (checking, 500m), (revenue, -500m)); // dated Day, inside the range

        var result = await UseCase(store).HandleAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 31));

        Assert.Equal(0m, result.NetIncome);
        Assert.Equal(0m, result.ActualCashChange);
        Assert.True(result.TiesOut);
        Assert.Empty(result.Lines);
    }

    /// <summary>
    /// Raw ILedgerStore over hand-written ledger lines, for the mismatch path the domain
    /// itself refuses to produce (JournalEntry.Post throws on an unbalanced entry).
    /// Only the two reads the use case makes are implemented.
    /// </summary>
    private sealed class RawLedgerStore(IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines) : ILedgerStore
    {
        public Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default)
            => Task.FromResult(accounts);

        public Task<IReadOnlyList<LedgerLine>> GetLedgerLinesAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<LedgerLine>>(
                lines.Where(l => l.Date >= from && l.Date <= to).ToList());

        public Task<JournalEntry?> FindEntryAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task AddEntryAsync(JournalEntry entry, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<Period?> FindPeriodAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<Period?> FindPeriodForDateAsync(DateOnly date, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Period>> ListPeriodsAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<DateOnly?> FindLockedThroughAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task AddPeriodAsync(Period period, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AccountBalance>> GetAccountBalancesAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task AppendAuditAsync(LedgerAuditRecord record, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<LedgerAuditRecord>> GetAuditRecordsAsync(IReadOnlyList<LedgerAction> actions, int take, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyDictionary<LedgerAction, int>> CountAuditRecordsByActionAsync(IReadOnlyList<LedgerAction> actions, CancellationToken ct = default) => throw new NotImplementedException();
        public Task SaveChangesAsync(CancellationToken ct = default) => throw new NotImplementedException();
    }
}
