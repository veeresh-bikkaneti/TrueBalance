using Application.Interfaces;
using Application.Ledger;
using Application.Payroll;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Domain.Pii;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Payroll;

/// <summary>
/// One payroll period goes in, one balanced journal entry comes out: gross is debited to the wage
/// expense account, net pay and every withholding line are credited. Nothing posts unless the
/// withholding lines add up to gross minus net. Accounts here are obviously fake.
/// </summary>
public sealed class PayrollPostingTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly PeriodStart = new(2026, 1, 1);
    private static readonly DateOnly PeriodEnd = new(2026, 1, 31);

    private static readonly Account Wages = Acct(11, "5100", "Fake Wages", AccountType.Expense);
    private static readonly Account Checking = Acct(12, "1000", "Fake Checking", AccountType.Asset);
    private static readonly Account Federal = Acct(13, "2210", "Fake Federal Withholding", AccountType.Liability);
    private static readonly Account Medicare = Acct(14, "2240", "Fake Medicare Payable", AccountType.Liability);

    [Fact]
    public async Task Gross_equals_net_plus_the_withholding_lines()
    {
        var (useCase, ledger, payroll) = Setup();

        var result = await useCase.HandleAsync(Command(1000m, 700m, Withheld(200m, 100m)));

        Assert.Equal(1000m, result.Gross);
        Assert.Equal(700m, result.Net);
        Assert.Equal(300m, result.Withheld);
        Assert.Equal(result.Gross, result.Net + result.Withheld);

        var saved = Assert.Single(payroll.Records);
        Assert.Equal(saved.Gross, saved.Net + saved.Withheld);
        Assert.Equal(2, saved.Withholdings.Count);
        Assert.Equal(result.EntryId, saved.PostedEntryId);
        Assert.NotEmpty(await ledger.GetLedgerLinesAsync(PeriodStart, PeriodEnd));
    }

    [Fact]
    public async Task The_posted_entry_is_balanced_and_lands_in_the_period_it_names()
    {
        var (useCase, ledger, _) = Setup();

        var result = await useCase.HandleAsync(Command(1000m, 700m, Withheld(200m, 100m)));

        var entry = await ledger.FindEntryAsync(result.EntryId);
        Assert.NotNull(entry);
        Assert.Equal(JournalEntryStatus.Posted, entry!.Status);
        Assert.Equal(0m, entry.Imbalance);
        Assert.Equal(PeriodEnd, entry.Date);
        var period = await ledger.FindPeriodAsync(entry.PeriodId);
        Assert.NotNull(period);
        Assert.True(period!.Contains(PeriodEnd), "The entry must land in the period that covers its pay date.");

        // Debit gross once, credit net pay and each withholding line.
        Assert.Equal(4, entry.Postings.Count);
        Assert.Equal(1000m, Line(entry, Wages));
        Assert.Equal(-700m, Line(entry, Checking));
        Assert.Equal(-200m, Line(entry, Federal));
        Assert.Equal(-100m, Line(entry, Medicare));
    }

    [Fact]
    public async Task A_record_whose_lines_do_not_add_up_to_gross_minus_net_is_refused()
    {
        var (useCase, ledger, payroll) = Setup();

        var refused = await Assert.ThrowsAsync<LedgerRuleException>(
            () => useCase.HandleAsync(Command(1000m, 700m, Withheld(200m, 50m))));

        Assert.Contains("add up", refused.Message);
        Assert.Empty(payroll.Records);
        Assert.Empty(await ledger.GetLedgerLinesAsync(PeriodStart, PeriodEnd));
    }

    [Theory]
    [InlineData(-1000, 700, 300)]
    [InlineData(1000, -700, 300)]
    [InlineData(1000, 700, -300)]
    public async Task A_negative_gross_net_or_withholding_is_refused(decimal gross, decimal net, decimal withheld)
    {
        var (useCase, ledger, payroll) = Setup();

        await Assert.ThrowsAsync<LedgerRuleException>(
            () => useCase.HandleAsync(new PostPayrollCommand(PeriodStart, PeriodEnd, gross, net,
                Wages.Id, Checking.Id,
                new[] { new PostPayrollWithholding(Federal.Id, "Federal income tax", withheld) }, "local")));

        Assert.Empty(payroll.Records);
        Assert.Empty(await ledger.GetLedgerLinesAsync(PeriodStart, PeriodEnd));
    }

    [Fact]
    public async Task A_withholding_account_that_is_not_a_tax_liability_is_refused()
    {
        var (useCase, ledger, payroll) = Setup();

        var refused = await Assert.ThrowsAsync<LedgerRuleException>(
            () => useCase.HandleAsync(Command(1000m, 700m,
                new[] { new PostPayrollWithholding(Wages.Id, "Federal income tax", 300m) })));

        Assert.Contains("liability", refused.Message);
        Assert.Empty(payroll.Records);
        Assert.Empty(await ledger.GetLedgerLinesAsync(PeriodStart, PeriodEnd));
    }

    private static PostPayrollCommand Command(decimal gross, decimal net, IReadOnlyList<PostPayrollWithholding> withholdings)
        => new(PeriodStart, PeriodEnd, gross, net, Wages.Id, Checking.Id, withholdings, "local");

    private static IReadOnlyList<PostPayrollWithholding> Withheld(decimal federal, decimal medicare)
        => new[]
        {
            new PostPayrollWithholding(Federal.Id, "Federal income tax", federal),
            new PostPayrollWithholding(Medicare.Id, "Medicare", medicare)
        };

    private static decimal Line(JournalEntry entry, Account account)
        => entry.Postings.Single(p => p.AccountId == account.Id).Amount;

    private static (PostPayroll UseCase, InMemoryLedgerStore Ledger, FakePayrollStore Payroll) Setup()
    {
        var ledger = new InMemoryLedgerStore();
        foreach (var account in new[] { Wages, Checking, Federal, Medicare }) ledger.AddAccount(account);
        ledger.AddPeriod(LedgerTestData.YearPeriod());
        var payroll = new FakePayrollStore();
        var useCase = new PostPayroll(payroll, ledger, new KeepText(), new FakeClock(Now),
            new DomainEventDispatcher(ledger));
        return (useCase, ledger, payroll);
    }

    private static Account Acct(int n, string code, string name, AccountType type)
    {
        var account = LedgerTestData.MakeAccount(n, code, name);
        account.Type = type;
        return account;
    }

    private sealed class KeepText : IPiiMasker
    {
        public string Mask(string text) => text;
        public PiiMaskingResult MaskDetailed(string text) => new(text, Array.Empty<MaskedValue>());
        public void Reload() { }
    }
}
