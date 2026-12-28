using Application.Expenses;
using Application.Interfaces;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record DeleteExpenseResult(Guid ExpenseId, bool Reversed, string Note);

/// <summary>
/// TD-055: takes an expense out. One that posted is reversed and kept as deleted, so the trail stays whole.
/// One that posted nothing is simply removed, and any statement line it leaned on stays where it is.
/// </summary>
public sealed class DeleteExpense(IExpenseStore expenses, ILedgerStore ledger, IImportStore imports, IClock clock,
    IPiiMasker masker, IDomainEventDispatcher dispatcher, BookLinking linking, IBookLinkStore links)
{
    public Task<DeleteExpenseResult> HandleAsync(Guid id, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var expense = await expenses.FindAsync(id, ct) ?? throw new LedgerRuleException("That expense is not on file.");
        var unlinked = await linking.RemoveAsync(ExpenseInsurance.Source, id, ct);
        await ExpenseTripAudit.ExpenseDeletedAsync(ledger, clock, expense, ct);
        var posted = expense.Status == ExpenseStatus.Posted;
        if (posted)
        {
            await ReverseOnceAsync(expense.PostedEntryId!.Value, ct);
            expense.MarkDeleted();
        }
        else
        {
            expenses.Remove(expense);
        }
        await expenses.SaveChangesAsync(ct);
        return new DeleteExpenseResult(id, posted, posted
            ? "Expense deleted. A reversing entry took it back out of your books."
            : unlinked
                ? "Expense deleted. Its insurance deposit is back where it was filed."
                : "Expense deleted. Nothing in your books changed.");
    }, ct);

    private async Task ReverseOnceAsync(Guid entryId, CancellationToken ct)
    {
        await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
        // The entry may have been reversed on the Ledger screen already. Once is enough.
        if (await ledger.FindEntryAsync(entryId, ct) is { Status: JournalEntryStatus.Posted } entry)
            await new ReverseEntry(ledger, clock, masker, dispatcher, imports)
                .HandleAsync(new ReverseEntryCommand(entry.Id, entry.Date, "Expense deleted", "local"), ct);
    }
}

public sealed record EditExpenseCommand(Guid Id, DateOnly Date, string PaidTo, decimal Amount);

/// <summary>TD-055: corrects the date, the payee or the amount. A posted expense is reversed and posted again, or not touched at all.</summary>
public sealed class EditExpense(IExpenseStore expenses, ILedgerStore ledger, IImportStore imports, IClock clock,
    IPiiMasker masker, IDomainEventDispatcher dispatcher, IBookLinkStore links, IVendorPaymentStore vendorPayments, UpdateExpense update)
{
    public Task<ExpenseDto> HandleAsync(EditExpenseCommand command, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var expense = await expenses.FindAsync(command.Id, ct) ?? throw new LedgerRuleException("That expense is not on file.");
        var year = expense.Date.Year;
        var changed = expense.Correct(command.Date, masker.Mask(command.PaidTo ?? string.Empty), command.Amount);
        if (changed.Count == 0) return GetExpenses.ToDto(expense);

        var amountChanged = changed.Contains("amount");
        // A matched expense would let go of its line, and the deposit would have nothing to pay back.
        var losesLine = expense.Status == ExpenseStatus.Matched && changed.Contains("date");
        if ((amountChanged || losesLine || expense.Date.Year != year)
            && (await links.ListAsync(ct)).Any(l => l.Source == ExpenseInsurance.Source && l.SourceId == expense.Id))
            throw new LedgerRuleException("An insurance deposit is linked to this expense. Change \"Reimbursed by insurance?\" to No first, then edit.");

        var moneyChanged = amountChanged || changed.Contains("date");
        if (expense.Status == ExpenseStatus.Posted && moneyChanged)
            await RepostAsync(expense, amountChanged, ct);
        else if (expense.Status == ExpenseStatus.Posted)
            // A payee typo moves no money, so the entry and any statement line matched to it stay together.
            await EnsureOpenAsync(expense.PostedEntryId!.Value, ct);
        else if (moneyChanged)
            await RematchAsync(expense, ct);

        await ExpenseTripAudit.ExpenseChangedAsync(ledger, clock, expense, changed, ct);
        await expenses.SaveChangesAsync(ct);
        return GetExpenses.ToDto(expense);
    }, ct);

    private async Task EnsureOpenAsync(Guid entryId, CancellationToken ct) => await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);

    /// <summary>The old entry is reversed on its own date and the same accounts are posted again with the corrected values.</summary>
    private async Task RepostAsync(ExpenseRecord expense, bool amountChanged, CancellationToken ct)
    {
        var old = await ledger.FindEntryAsync(expense.PostedEntryId!.Value, ct);
        if (old is not { Status: JournalEntryStatus.Posted })
            throw new LedgerRuleException("The entry for this expense was already reversed. Delete the expense and add it again.");
        if (amountChanged && old.Postings.Count > 2)
            throw new LedgerRuleException("This expense is split. To change its amount, delete it and split it again.");
        var lines = old.Postings
            .Select(p => new PostSplitEntryLine(p.AccountId, amountChanged ? Math.Sign(p.Amount) * expense.Amount : p.Amount, p.Memo))
            .ToList();

        // Reversing also sends a tied statement line back to waiting. The person matches it to the new entry.
        await new ReverseEntry(ledger, clock, masker, dispatcher, imports)
            .HandleAsync(new ReverseEntryCommand(old.Id, old.Date, "Expense corrected", "local"), ct);
        var entryId = await new PostSplitEntry(ledger, clock, masker, dispatcher).HandleAsync(
            new PostSplitEntryCommand(expense.Date, $"Expense: {expense.PaidTo}", lines, "local"), ct);
        await MoveVendorAsync(old.Id, entryId, ct);
        expense.MarkPosted(entryId);
        await ExpenseTripAudit.ExpensePostedAsync(ledger, clock, expense.Id, entryId, ct);
    }

    private async Task MoveVendorAsync(Guid from, Guid to, CancellationToken ct)
    {
        if (await vendorPayments.FindByEntryAsync(from, ct) is not { } link) return;
        await vendorPayments.RemoveAsync(link, ct);
        await VendorPaymentAudit.AppendAsync(ledger, LedgerAction.VendorPaymentUnlinked, "local", clock.UtcNow, from, "vendor payment unlinked", ct);
        await vendorPayments.AddAsync(VendorPayment.Create(link.VendorId, to, link.PaidBy, clock.UtcNow), ct);
        await VendorPaymentAudit.AppendAsync(ledger, LedgerAction.VendorPaymentLinked, "local", clock.UtcNow, to, "vendor payment linked", ct);
    }

    /// <summary>A new date or amount may belong to another statement line. A new payee alone keeps the line it has.</summary>
    private async Task RematchAsync(ExpenseRecord expense, CancellationToken ct)
    {
        expense.DropMatch();
        if (expense.PaidWith is PaidWith.BusinessCard or PaidWith.DebitOrBank)
            await update.MatchCardLineAsync(expense, ct);
    }
}
