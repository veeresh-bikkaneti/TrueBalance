using Application.Charts;
using Application.Expenses;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>TD-055: household healthcare paid back by insurance. The deposit comes off Healthcare once.</summary>
public sealed class ExpenseInsurance(IExpenseStore expenses, ILedgerStore ledger, IBookSettingsStore settings, IClock clock,
    BookLinking linking, IBookLinkStore links, IImportStore imports)
{
    internal const string Source = "insurance";
    private const string Healthcare = "Healthcare";

    public Task<ExpenseDto> AnswerAsync(Guid expenseId, InsuranceAnswer answer, CancellationToken ct = default)
        => links.InTransactionAsync(async () =>
        {
            var (expense, _) = await HealthcareExpenseAsync(expenseId, ct);
            if (!Enum.IsDefined(answer)) throw new LedgerRuleException("Answer Yes, No or Not yet.");
            if (answer != InsuranceAnswer.Yes) await linking.RemoveAsync(Source, expenseId, ct);
            expense.SetInsuranceAnswer(answer);
            await ExpenseTripAudit.ExpenseChangedAsync(ledger, clock, expense, ["insurance answer"], ct);
            await expenses.SaveChangesAsync(ct);
            return GetExpenses.ToDto(expense);
        }, ct);

    public Task<ExpenseDto> LinkDepositAsync(Guid expenseId, Guid depositEntryId, CancellationToken ct = default)
        => links.InTransactionAsync(async () =>
        {
            var (expense, healthcare) = await HealthcareExpenseAsync(expenseId, ct);
            if (expense.InsuranceAnswer != InsuranceAnswer.Yes)
                throw new LedgerRuleException("Answer Yes to \"Reimbursed by insurance?\" first.");
            if (expense.Status is not (ExpenseStatus.Posted or ExpenseStatus.Matched))
                throw new LedgerRuleException("Post this expense first.");
            // Only money that really sits in Healthcare can be paid back out of it.
            var cost = await EntryOfAsync(expense, imports, ct) is { } costId ? await ledger.FindEntryAsync(costId, ct) : null;
            var inHealthcare = cost is { Status: JournalEntryStatus.Posted }
                ? cost.Postings.Where(p => p.AccountId == healthcare.Id).Sum(p => p.Amount) : 0m;
            if (inHealthcare <= 0m)
                throw new LedgerRuleException("This expense is not in Healthcare in your books yet. Post its bank line to Healthcare first.");
            var deposit = await ledger.FindEntryAsync(depositEntryId, ct);
            if (deposit is not { Status: JournalEntryStatus.Posted } || deposit.ReversesEntryId is not null)
                throw new LedgerRuleException("That deposit is not in your books.");
            if (deposit.Date.Year != expense.Date.Year)
                throw new LedgerRuleException("Paid back in another year: that is a note only, so nothing moves.");
            var accounts = (await ledger.GetAccountsAsync(ct)).ToDictionary(a => a.Id);
            var into = deposit.Postings.Where(p => p.Amount > 0m && accounts[p.AccountId].Type == AccountType.Asset).ToList();
            var filed = deposit.Postings.Where(p => p.Amount < 0m).ToList();
            if (into.Count != 1 || filed.Count != 1)
                throw new LedgerRuleException("Pick a simple deposit: one account in, one category.");
            var category = accounts[filed[0].AccountId];
            if (category.Id != healthcare.Id && category.Type != AccountType.Revenue)
                throw new LedgerRuleException($"That entry is filed under {category.Name}.");
            await linking.ReclassAsync(Source, expenseId, depositEntryId, category.Id, healthcare.Id,
                Math.Min(into[0].Amount, inHealthcare), ct);
            return GetExpenses.ToDto(expense);
        }, ct);

    /// <summary>The entry that holds this expense's money: its own, the matched one, or the one its matched line posted.</summary>
    internal static async Task<Guid?> EntryOfAsync(ExpenseRecord expense, IImportStore? imports, CancellationToken ct)
        => expense.PostedEntryId ?? expense.MatchedEntryId
            ?? (imports is not null && expense.MatchedStagedRowId is { } rowId ? (await imports.FindRowAsync(rowId, ct))?.JournalEntryId : null);

    private async Task<(ExpenseRecord Expense, Account Healthcare)> HealthcareExpenseAsync(Guid id, CancellationToken ct)
    {
        if (!await settings.IsHouseholdAsync(ct))
            throw new LedgerRuleException("Insurance reimbursement is for household books.");
        var expense = await expenses.FindAsync(id, ct) ?? throw new LedgerRuleException("That expense is not on file.");
        var account = (await ledger.GetAccountsAsync(ct)).FirstOrDefault(a => a.Id == expense.CategoryAccountId);
        if (account is null || account.Name != Healthcare)
            throw new LedgerRuleException("This question is only for a Healthcare expense.");
        return (expense, account);
    }
}
