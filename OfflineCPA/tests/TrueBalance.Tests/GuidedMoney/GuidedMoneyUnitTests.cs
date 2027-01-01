using Application.GuidedMoney;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>BG-377 and the shared pieces: the event invariant, the Dr/Cr preview, the account helper and the pure line builder.</summary>
public class GuidedMoneyUnitTests
{
    private static readonly DateOnly Day = new(2026, 12, 20);

    private static Account Acct(string code, string name, AccountType type, bool active = true) =>
        new() { Code = code, Name = name, Type = type, IsActive = active };

    [Fact]
    public void A_money_event_that_does_not_balance_is_refused()
    {
        var bank = Guid.NewGuid();
        var tax = Guid.NewGuid();
        var unbalanced = () => new MoneyEvent("test", Guid.NewGuid(), Day, bank, -100m,
            new[] { new EventLine(tax, 99.99m) }, "memo", new EntryChoice("new"), "payment");
        Assert.Throws<ArgumentException>(unbalanced);
    }

    [Fact]
    public void A_money_event_cannot_post_its_money_account_as_a_line()
    {
        var bank = Guid.NewGuid();
        var self = () => new MoneyEvent("test", Guid.NewGuid(), Day, bank, -100m,
            new[] { new EventLine(bank, 100m) }, "memo", new EntryChoice("new"), "payment");
        Assert.Throws<ArgumentException>(self);
    }

    [Fact]
    public void A_split_with_mixed_signs_balances_and_keeps_every_line()
    {
        // The card payout shape (BG-379): net bank debit, gross sales credit, fee debit, sales tax credit.
        var bank = Guid.NewGuid();
        var sales = Guid.NewGuid();
        var fee = Guid.NewGuid();
        var tax = Guid.NewGuid();
        var payout = new MoneyEvent("test", Guid.NewGuid(), Day, bank, 1842.15m,
            new[] { new EventLine(sales, -1800m), new EventLine(fee, 65.85m), new EventLine(tax, -108m) },
            "Card payout", new EntryChoice("new"), "deposit", sales);
        Assert.Equal(3, payout.Lines.Count);
        Assert.Equal(0m, payout.SignedAmount + payout.Lines.Sum(l => l.Amount));
    }

    [Fact]
    public void A_multi_line_event_without_a_category_is_refused()
    {
        var bank = Guid.NewGuid();
        var sales = Guid.NewGuid();
        var fee = Guid.NewGuid();
        var noCategory = () => new MoneyEvent("test", Guid.NewGuid(), Day, bank, 100m,
            new[] { new EventLine(fee, -40m), new EventLine(sales, -60m) }, "Card payout", new EntryChoice("new"), "deposit");
        Assert.Throws<ArgumentException>(noCategory);
    }

    [Fact]
    public void A_category_that_is_not_one_of_the_line_accounts_is_refused()
    {
        var bank = Guid.NewGuid();
        var sales = Guid.NewGuid();
        var fee = Guid.NewGuid();
        var stranger = () => new MoneyEvent("test", Guid.NewGuid(), Day, bank, 100m,
            new[] { new EventLine(fee, -40m), new EventLine(sales, -60m) }, "Card payout", new EntryChoice("new"), "deposit",
            Guid.NewGuid());
        Assert.Throws<ArgumentException>(stranger);
    }

    [Fact]
    public void A_multi_line_event_keeps_the_category_it_was_given_not_its_first_line()
    {
        var bank = Guid.NewGuid();
        var sales = Guid.NewGuid();
        var fee = Guid.NewGuid();
        var payout = new MoneyEvent("test", Guid.NewGuid(), Day, bank, 100m,
            new[] { new EventLine(fee, -40m), new EventLine(sales, -60m) }, "Card payout", new EntryChoice("new"), "deposit", sales);
        Assert.Equal(sales, payout.CategoryAccountId);
        Assert.Equal("deposit", payout.Noun);
    }

    [Fact]
    public void A_single_line_event_defaults_its_category_to_that_line()
    {
        var bank = Guid.NewGuid();
        var tax = Guid.NewGuid();
        var evt = new MoneyEvent("test", Guid.NewGuid(), Day, bank, -100m,
            new[] { new EventLine(tax, 100m) }, "memo", new EntryChoice("new"), "payment");
        Assert.Equal(tax, evt.CategoryAccountId);
    }

    [Fact]
    public void The_preview_lists_debits_first_and_balances()
    {
        var bank = Acct("1000", "Operating Checking", AccountType.Asset);
        var tax = Acct("2260", "Sales Tax Payable", AccountType.Liability);
        var evt = new MoneyEvent("test", Guid.NewGuid(), Day, bank.Id, -1236.40m,
            new[] { new EventLine(tax.Id, 1236.40m, "Oct to Dec 2026 return") }, "Oct to Dec 2026 return", new EntryChoice("new"), "payment");

        var preview = EntryPreview.Of(evt, new Dictionary<Guid, Account> { [bank.Id] = bank, [tax.Id] = tax },
            new HashSet<Guid>());

        Assert.True(preview.Balances);
        Assert.Equal("2260", preview.Lines[0].Code);
        Assert.Equal(1236.40m, preview.Lines[0].Debit);
        Assert.Equal("1000", preview.Lines[1].Code);
        Assert.Equal(1236.40m, preview.Lines[1].Credit);
    }

    [Fact]
    public void An_account_already_in_the_chart_is_reused_only_when_name_and_type_match()
    {
        var chart = new[] { Acct("2100", "Notes Payable", AccountType.Liability) };

        var plan = AccountOnFirstUse.Plan(chart, "2100", "Notes Payable", AccountType.Liability);

        Assert.False(plan.WillBeAdded);
        Assert.Same(chart[0], plan.Account);
    }

    [Fact]
    public void A_free_code_is_planned_as_a_new_account_without_touching_the_chart()
    {
        var chart = new[] { Acct("1000", "Operating Checking", AccountType.Asset) };

        var plan = AccountOnFirstUse.Plan(chart, "2500", "Customer Deposits", AccountType.Liability);

        Assert.True(plan.WillBeAdded);
        Assert.Equal("2500", plan.Account.Code);
        Assert.Equal("Customer Deposits", plan.Account.Name);
        Assert.Equal(AccountType.Liability, plan.Account.Type);
        Assert.Single(chart);
    }

    [Fact]
    public void A_code_held_by_the_users_own_account_is_never_used_or_changed()
    {
        // The user renamed 1100 to their own account. The flow must refuse, not borrow or rename it.
        var held = Acct("1100", "Cash in Transit", AccountType.Asset);
        var chart = new[] { held };

        var refusal = Assert.Throws<LedgerRuleException>(() =>
            AccountOnFirstUse.Plan(chart, "1100", "Accounts Receivable", AccountType.Asset));

        Assert.Contains("Cash in Transit", refusal.Message);
        Assert.Equal("Cash in Transit", held.Name);
    }

    [Fact]
    public void A_code_held_with_the_right_name_but_inactive_is_refused()
    {
        var chart = new[] { Acct("2100", "Notes Payable", AccountType.Liability, active: false) };

        Assert.Throws<LedgerRuleException>(() => AccountOnFirstUse.Plan(chart, "2100", "Notes Payable", AccountType.Liability));
    }

    [Fact]
    public void A_name_taken_under_another_code_with_the_wrong_type_is_refused()
    {
        var chart = new[] { Acct("2900", "Customer Deposits", AccountType.Asset) };

        Assert.Throws<LedgerRuleException>(() => AccountOnFirstUse.Plan(chart, "2500", "customer deposits", AccountType.Liability));
    }

    [Fact]
    public void The_sales_tax_line_builder_puts_the_tax_on_2260_and_the_total_on_the_bank()
    {
        var input = new SalesTaxPaymentInput(Day, "Oct to Dec 2026", "Example State", 1236.40m, 0m, null, Guid.NewGuid(), null);
        var tax = Guid.NewGuid();
        var bank = input.PaidFromAccountId;

        var evt = SalesTaxPaymentLines.Build(input, Guid.NewGuid(), tax, bank, null);

        Assert.Equal(-1236.40m, evt.SignedAmount);
        Assert.Single(evt.Lines);
        Assert.Equal(1236.40m, evt.Lines[0].Amount);
        Assert.Equal(tax, evt.Lines[0].AccountId);
        Assert.Equal("new", evt.Entry.Mode);
        Assert.Equal("payment", evt.Noun);
        Assert.Equal(tax, evt.CategoryAccountId);
    }

    [Fact]
    public void A_late_fee_adds_its_own_expense_line_and_the_bank_pays_both()
    {
        var input = new SalesTaxPaymentInput(Day, "Oct to Dec 2026", null, 1236.40m, 25m, Guid.NewGuid(), Guid.NewGuid(), null);
        var fee = input.FeeAccountId!.Value;
        var tax = Guid.NewGuid();

        var evt = SalesTaxPaymentLines.Build(input, Guid.NewGuid(), tax, input.PaidFromAccountId, fee);

        Assert.Equal(-1261.40m, evt.SignedAmount);
        Assert.Equal(2, evt.Lines.Count);
        Assert.Equal(25m, evt.Lines[1].Amount);
        Assert.Equal(fee, evt.Lines[1].AccountId);
        Assert.Equal(tax, evt.CategoryAccountId);
    }
}
