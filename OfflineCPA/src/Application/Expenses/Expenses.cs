using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Expenses;

public sealed record ExpenseDto(
    Guid Id, DateOnly Date, string PaidTo, decimal Amount, string Purpose, PaidWith PaidWith,
    bool ReceiptKept, Guid? ReceiptPaperId, Guid? CategoryAccountId, Guid? MatchedStagedRowId,
    Guid? MatchedEntryId, PersonalCardChoice? PersonalCardChoice, Guid? SourcePaperId, ExpenseStatus Status,
    Guid? PostedEntryId);

public sealed class GetExpenses(IExpenseStore expenses)
{
    public async Task<IReadOnlyList<ExpenseDto>> HandleAsync(CancellationToken ct = default)
    {
        var list = await expenses.ListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    internal static ExpenseDto ToDto(ExpenseRecord e)
        => new(e.Id, e.Date, e.PaidTo, e.Amount, e.Purpose, e.PaidWith, e.ReceiptKept, e.ReceiptPaperId,
            e.CategoryAccountId, e.MatchedStagedRowId, e.MatchedEntryId, e.PersonalCardChoice, e.SourcePaperId,
            e.Status, e.PostedEntryId);
}

public sealed record UpdateExpenseCommand(Guid Id, Guid? CategoryAccountId, string? Purpose, PersonalCardChoice? PersonalCardChoice);

/// <summary>Sets the category (always picked by the person, never guessed), the purpose, and the personal-card choice.</summary>
public sealed class UpdateExpense(IExpenseStore expenses, ILedgerStore ledger, IPiiMasker masker)
{
    public async Task<ExpenseDto> HandleAsync(UpdateExpenseCommand command, CancellationToken ct = default)
    {
        var expense = await expenses.FindAsync(command.Id, ct)
            ?? throw new LedgerRuleException("That expense is not on file.");
        if (expense.Status == ExpenseStatus.Posted)
            throw new LedgerRuleException("That expense is already posted.");

        if (command.CategoryAccountId is { } accountId)
        {
            var accounts = await ledger.GetAccountsAsync(ct);
            if (!accounts.Any(a => a.Id == accountId))
                throw new LedgerRuleException("That account is not in your chart.");
            expense.SetCategory(accountId);
        }
        if (command.Purpose is not null)
            expense.SetPurpose(masker.Mask(command.Purpose));
        if (command.PersonalCardChoice is { } choice)
        {
            if (expense.PaidWith != PaidWith.PersonalCard)
                throw new LedgerRuleException("That choice is only for an expense paid with a personal card.");
            expense.SetPersonalCardChoice(choice);
        }

        if (expense.Status == ExpenseStatus.ReadyToPost && expense.CategoryAccountId is null)
            throw new LedgerRuleException("Pick a category account first.");

        await expenses.SaveChangesAsync(ct);
        return GetExpenses.ToDto(expense);
    }
}

public sealed record PostExpenseResult(Guid ExpenseId, bool Posted, Guid? EntryId, string Note);

/// <summary>
/// Posts one expense as a balanced ledger entry through the existing ledger use cases.
/// A matched expense posts nothing new; a business-card expense with no match waits for the statement line.
/// </summary>
public sealed class PostExpense(IExpenseStore expenses, ILedgerStore ledger, IClock clock, IPiiMasker masker)
{
    public async Task<PostExpenseResult> HandleAsync(Guid id, CancellationToken ct = default)
    {
        var expense = await expenses.FindAsync(id, ct)
            ?? throw new LedgerRuleException("That expense is not on file.");
        if (expense.Status == ExpenseStatus.Posted)
            throw new LedgerRuleException("That expense is already posted.");
        if (expense.Status == ExpenseStatus.Matched)
            return new PostExpenseResult(expense.Id, false, null,
                "Matches a card line already in your books, so it posts nothing new.");
        if (expense.CategoryAccountId is null)
            throw new LedgerRuleException("Pick a category account first.");
        if (string.IsNullOrWhiteSpace(expense.Purpose))
            throw new LedgerRuleException("A business expense needs a business purpose first.");

        var creditAccountId = await CreditAccountForAsync(expense, ct);
        var entryId = await new PostSimpleEntry(ledger, clock, masker).HandleAsync(
            new PostSimpleEntryCommand(expense.Date, $"Expense: {expense.PaidTo}",
                expense.CategoryAccountId.Value, creditAccountId, expense.Amount, expense.Purpose, "local"), ct);

        expense.MarkPosted(entryId);
        await expenses.SaveChangesAsync(ct);
        return new PostExpenseResult(expense.Id, true, entryId, "Posted as a balanced entry.");
    }

    /// <summary>
    /// The credit side of the entry: cash comes out of a cash account; a personal card needs the person's
    /// own choice — "Pay me back later" (a liability account) or "Count it as money I put in" (an equity
    /// account). TrueBalance picks neither for them. [Inferred; recordkeeping support only.]
    /// </summary>
    private async Task<Guid> CreditAccountForAsync(ExpenseRecord expense, CancellationToken ct)
    {
        var accounts = (await ledger.GetAccountsAsync(ct)).Where(a => a.IsActive).ToList();
        switch (expense.PaidWith)
        {
            case PaidWith.Cash:
            {
                var cash = accounts.FirstOrDefault(a => a.Type == AccountType.Asset
                    && a.Name.Contains("cash", StringComparison.OrdinalIgnoreCase));
                return cash?.Id ?? throw new LedgerRuleException("Add a cash account to your chart first, then post this expense.");
            }
            case PaidWith.PersonalCard:
            {
                if (expense.PersonalCardChoice is null)
                    throw new LedgerRuleException("Choose how to record this personal-card expense first: pay me back later, or count it as money I put in.");
                var type = expense.PersonalCardChoice == PersonalCardChoice.PayMeBackLater
                    ? AccountType.Liability : AccountType.Equity;
                var account = accounts.FirstOrDefault(a => a.Type == type);
                return account?.Id ?? throw new LedgerRuleException(
                    $"Your chart has no active {(type == AccountType.Liability ? "liability" : "equity")} account to credit. Add one first.");
            }
            default:
                throw new LedgerRuleException(
                    "This was paid with the business card and is not in your books yet. Import the statement line first; the expense then attaches to it.");
        }
    }
}
