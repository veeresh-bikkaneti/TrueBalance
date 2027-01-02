using Application.Charts;
using Application.Imports;
using Application.Interfaces;
using Application.Ledger;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Expenses;

public sealed record ExpenseDto(
    Guid Id, DateOnly Date, string PaidTo, decimal Amount, string Purpose, PaidWith PaidWith,
    bool ReceiptKept, Guid? ReceiptPaperId, Guid? CategoryAccountId, Guid? CreditAccountId, Guid? MatchedStagedRowId,
    Guid? MatchedEntryId, PersonalCardChoice? PersonalCardChoice, Guid? SourcePaperId, ExpenseStatus Status,
    Guid? PostedEntryId, bool WaitingForCardLine = false, InsuranceAnswer InsuranceAnswer = InsuranceAnswer.None,
    bool PurposeRequired = true, InsuranceDepositDto? InsuranceDeposit = null);

/// <summary>The deposit that paid a Healthcare expense back.</summary>
public sealed record InsuranceDepositDto(Guid EntryId, DateOnly Date, decimal Amount);

public sealed class GetExpenses(IExpenseStore expenses, IImportStore imports, ILedgerStore ledger, IPiiMasker masker)
{
    /// <summary>An expense whose card line posted after it was filed is shown as matched, the same answer Post gives.</summary>
    public async Task<IReadOnlyList<ExpenseDto>> HandleAsync(CancellationToken ct = default)
    {
        var (rows, lines, list, links) = await TransferGuard.LoadAsync(imports, ledger, expenses, ct);
        var booked = TransferGuard.FindBookedEntries(list, rows, lines, masker, links);
        var onFile = rows.ToDictionary(r => r.Id);
        var deposits = links.Where(l => l.Source == ExpenseInsurance.Source).ToDictionary(l => l.SourceId, l => DepositOf(l.EntryId, lines));
        return list.Select(e => Stand(e) with { InsuranceDeposit = deposits.GetValueOrDefault(e.Id) }).ToList();

        ExpenseDto Stand(ExpenseRecord e)
        {
            if (booked.TryGetValue(e.Id, out var entryId))
                return ToDto(e) with { Status = ExpenseStatus.Matched, MatchedEntryId = entryId };
            if (e.Status != ExpenseStatus.Matched || e.MatchedEntryId is not null || e.MatchedStagedRowId is not { } rowId)
                return ToDto(e);
            // The rows on file leave out discarded ones. Older versions left an expense matched to such a line.
            if (!onFile.TryGetValue(rowId, out var row)) e.ReleaseMatch();
            return ToDto(e) with { WaitingForCardLine = row is { Status: not StagedRowStatus.Posted } };
        }
    }

    /// <summary>A linked deposit has one line in and one line out, so the line in is its amount.</summary>
    private static InsuranceDepositDto? DepositOf(Guid entryId, IReadOnlyList<LedgerLine> lines)
        => lines.FirstOrDefault(l => l.EntryId == entryId && l.Amount > 0m) is { } line
            ? new InsuranceDepositDto(entryId, line.Date, line.Amount)
            : null;

    /// <summary>BG-300: lets go of a line an older version discarded without releasing the expense.</summary>
    internal static async Task ReleaseDiscardedAsync(ExpenseRecord expense, IImportStore imports, CancellationToken ct)
    {
        if (expense.MatchedEntryId is null && expense.MatchedStagedRowId is { } rowId
            && await imports.FindRowAsync(rowId, ct) is null or { Status: StagedRowStatus.Discarded })
            expense.ReleaseMatch();
    }

    internal static ExpenseDto ToDto(ExpenseRecord e)
        => new(e.Id, e.Date, e.PaidTo, e.Amount, e.Purpose, e.PaidWith, e.ReceiptKept, e.ReceiptPaperId,
            e.CategoryAccountId, e.CreditAccountId, e.MatchedStagedRowId, e.MatchedEntryId, e.PersonalCardChoice,
            e.SourcePaperId, e.Status, e.PostedEntryId, InsuranceAnswer: e.InsuranceAnswer, PurposeRequired: e.PurposeRequired);
}

public sealed record UpdateExpenseCommand(Guid Id, Guid? CategoryAccountId, string? Purpose,
    PersonalCardChoice? PersonalCardChoice, Guid? CreditAccountId, PaidWith? PaidWith);

/// <summary>Sets the category (always picked by the person, never guessed), the purpose, the personal-card choice,
/// how the expense was paid, and the account the money came out of (also always picked, never guessed).</summary>
public sealed class UpdateExpense(IExpenseStore expenses, ILedgerStore ledger, IImportStore imports, IPiiMasker masker, IClock clock)
{
    public async Task<ExpenseDto> HandleAsync(UpdateExpenseCommand command, CancellationToken ct = default)
    {
        var changed = new List<string>();
        var expense = await expenses.FindAsync(command.Id, ct)
            ?? throw new LedgerRuleException("That expense is not on file.");
        if (expense.Status == ExpenseStatus.Posted)
            throw new LedgerRuleException("That expense is already posted.");
        await GetExpenses.ReleaseDiscardedAsync(expense, imports, ct);
        var moves = (command.CategoryAccountId is { } to && to != expense.CategoryAccountId)
            || (command.PaidWith is { } with && with != expense.PaidWith)
            || (command.CreditAccountId is { } from && from != expense.CreditAccountId);
        if (moves && (await ledger.ListBookLinksAsync(ct)).Any(l => l.Source == ExpenseInsurance.Source && l.SourceId == expense.Id))
            throw new LedgerRuleException("An insurance deposit is linked to this expense. Change \"Reimbursed by insurance?\" to No first.");

        if (command.CategoryAccountId is { } accountId)
        {
            await ledger.EnsureOpenForDateAsync(expense.Date, ct);
            var accounts = await ledger.GetAccountsAsync(ct);
            var category = accounts.FirstOrDefault(a => a.Id == accountId)
                ?? throw new LedgerRuleException("That account is not in your chart.");
            if (category.Type != Domain.Enums.AccountType.Expense)
                throw new LedgerRuleException("An expense can only be filed under an expense account. Pick one from the expense list.");
            expense.SetCategory(accountId);
            changed.Add("category");
        }
        if (command.Purpose is not null)
        {
            expense.SetPurpose(masker.Mask(command.Purpose));
            changed.Add("purpose");
        }
        if (command.PersonalCardChoice is { } choice)
        {
            if (expense.PaidWith != PaidWith.PersonalCard)
                throw new LedgerRuleException("That choice is only for an expense paid with a personal card.");
            expense.SetPersonalCardChoice(choice);
            changed.Add("personal card choice");
        }
        if (command.PaidWith is { } paidWith && paidWith != expense.PaidWith)
        {
            expense.SetPaidWith(paidWith);
            changed.Add("paid with");
            if (paidWith is PaidWith.BusinessCard or PaidWith.DebitOrBank)
                await MatchCardLineAsync(expense, ct);
        }
        if (command.CreditAccountId is { } creditAccountId)
        {
            var accounts = await ledger.GetAccountsAsync(ct);
            var account = accounts.FirstOrDefault(a => a.Id == creditAccountId)
                ?? throw new LedgerRuleException("That account is not in your chart.");
            var required = RequiredCreditAccountType(expense);
            if (account.Type != required)
                throw new LedgerRuleException($"That account is not a {required.ToString().ToLowerInvariant()} account, which is what this expense needs.");
            expense.SetCreditAccount(creditAccountId);
            changed.Add("credit account");
            if (expense.PaidWith is PaidWith.BusinessCard or PaidWith.DebitOrBank)
            {
                // The first match ran before the card was known; it may sit on the other card.
                expense.DetachEntry();
                if (expense.MatchedStagedRowId is null) await MatchCardLineAsync(expense, ct);
            }
        }

        // A missing category does not stop the save: the row keeps what was picked, and Post asks for the rest.
        // The audit row joins the same unit of work, so one save writes the change and its row.
        if (changed.Count > 0)
            await ExpenseTripAudit.ExpenseChangedAsync(ledger, clock, expense, changed, ct);
        await expenses.SaveChangesAsync(ct);
        return GetExpenses.ToDto(expense);
    }

    /// <summary>The account type the expense's credit side needs: asset for cash; liability or equity for a personal card, per the person's choice.</summary>
    internal static AccountType RequiredCreditAccountType(ExpenseRecord expense) => expense.PaidWith switch
    {
        PaidWith.Cash or PaidWith.DebitOrBank => AccountType.Asset,
        PaidWith.PersonalCard => expense.PersonalCardChoice is null
            ? throw new LedgerRuleException("Choose how to record this personal-card expense first: pay me back later, or count it as money I put in.")
            : expense.PersonalCardChoice == PersonalCardChoice.PayMeBackLater ? AccountType.Liability : AccountType.Equity,
        PaidWith.NotKnown => throw new LedgerRuleException("Pick how this was paid first."),
        _ => AccountType.Liability
    };

    /// <summary>Picking business card runs the no-double-count match right then; a match attaches the expense to that line.</summary>
    internal async Task MatchCardLineAsync(ExpenseRecord expense, CancellationToken ct)
    {
        var stagedRows = new List<StagedRow>();
        foreach (var batch in await imports.GetBatchesAsync(ct))
            stagedRows.AddRange(await imports.GetRowsAsync(batch.Id, ct));
        var ledgerLines = await ledger.GetLedgerLinesAsync(
            expense.Date.AddDays(-ExpenseMatcher.DateWindowDays), expense.Date.AddDays(ExpenseMatcher.DateWindowDays), ct);
        var others = (await expenses.ListAsync(ct)).Where(e => e.Id != expense.Id).ToList();
        var claimedRows = others.Where(e => e.MatchedStagedRowId is not null).Select(e => e.MatchedStagedRowId!.Value).ToHashSet();
        // BG-236: an already-posted card expense has had its money put in the books once; its
        // entry is claimed too, so a second expense never attaches to the same posted entry.
        var claimedEntries = others.Where(e => e.MatchedEntryId is not null).Select(e => e.MatchedEntryId!.Value)
            .Concat(others.Where(e => e.Status == ExpenseStatus.Posted && e.PostedEntryId is not null)
                .Select(e => e.PostedEntryId!.Value))
            .ToHashSet();
        claimedEntries.UnionWith((await ledger.ListBookLinksAsync(ct)).Select(l => l.EntryId));
        var assets = await ledger.AssetAccountIdsAsync(ct);
        if (expense.CreditAccountId is { } card)
        {
            var onCard = ledgerLines.Where(l => l.AccountId == card).Select(l => l.EntryId).ToHashSet();
            ledgerLines = ledgerLines.Where(l => onCard.Contains(l.EntryId)).ToList();
        }

        var row = ExpenseMatcher.MatchStagedRow(expense.PaidWith, expense.Amount, expense.Date, expense.PaidTo, stagedRows, claimedRows, masker, assets);
        if (row is not null) expense.AttachToStagedRow(row.Id);
        else
        {
            var line = ExpenseMatcher.MatchLedgerLine(expense.PaidWith, expense.Amount, expense.Date, expense.PaidTo, ledgerLines, claimedEntries, masker, assets);
            if (line is not null) expense.AttachToEntry(line.EntryId);
        }
    }
}

public sealed record PostExpenseResult(Guid ExpenseId, bool Posted, Guid? EntryId, string Note);

/// <summary>
/// Posts one expense as a balanced ledger entry through the existing ledger use cases.
/// A matched expense posts nothing new; a business-card expense with no match posts against the
/// card payable account the person picked (BG-236). An expense filed under several categories
/// posts as one entry: one debit line per category, one credit line for the whole amount.
/// </summary>
public sealed class PostExpense(IExpenseStore expenses, ILedgerStore ledger, IClock clock, IPiiMasker masker,
    IVendorPaymentStore vendorPayments, IDomainEventDispatcher dispatcher, IVendorStore vendors, IImportStore imports,
    IBookSettingsStore? settings = null)
{
    public async Task<PostExpenseResult> HandleAsync(Guid id, CancellationToken ct = default, Guid? vendorId = null,
        IReadOnlyList<SplitLine>? splitLines = null)
    {
        var split = splitLines is { Count: > 0 } ? splitLines : null;
        var expense = await expenses.FindAsync(id, ct)
            ?? throw new LedgerRuleException("That expense is not on file.");
        if (expense.Status == ExpenseStatus.Posted)
            throw new LedgerRuleException("That expense is already posted.");
        await GetExpenses.ReleaseDiscardedAsync(expense, imports, ct);
        // The statement line may have posted since this expense was last touched.
        var (rows, lines, allExpenses, links) = await TransferGuard.LoadAsync(imports, ledger, expenses, ct);
        var foundHere = TransferGuard.FindBookedEntries(allExpenses, rows, lines, masker, links).TryGetValue(expense.Id, out var bookedEntryId);
        if (foundHere) expense.AttachToEntry(bookedEntryId);
        // A link always points at a real vendor: refuse before posting anything.
        await ledger.EnsureOpenForDateAsync(expense.Date, ct);
        if (expense.MatchedEntryId is { } checkMatchedEntryId)
            await ledger.EnsureEntryPeriodOpenAsync(checkMatchedEntryId, ct);
        if (vendorId is { } checkVendorId && await vendors.FindAsync(checkVendorId, ct) is null)
            throw new VendorNotFoundException();
        if (expense.Status == ExpenseStatus.Matched)
        {
            // A matched expense posts nothing new; it links the matched ledger entry instead.
            if (vendorId is { } matchedVendorId && expense.MatchedEntryId is { } matchedEntryId)
            {
                await LinkAsync(matchedVendorId, matchedEntryId,
                    expense.PaidWith is PaidWith.BusinessCard or PaidWith.DebitOrBank ? PaidByFor(expense.PaidWith) : PaidBy.NotKnown, ct);
                // Save the link and its audit row in one save.
                await ledger.SaveChangesAsync(ct);
            }
            if (foundHere)
            {
                await ExpenseTripAudit.ExpenseChangedAsync(ledger, clock, expense, ["matched card line"], ct);
                await expenses.SaveChangesAsync(ct);
            }
            var waiting = expense.MatchedEntryId is null
                && rows.Any(r => r.Id == expense.MatchedStagedRowId && r.Status != StagedRowStatus.Posted);
            return new PostExpenseResult(expense.Id, false, null, waiting
                ? "Its card line is imported but not posted yet. Post that line on Sort and post, and this expense is covered."
                : "Matches a card line already in your books, so it posts nothing new.");
        }
        if (expense.PaidWith == PaidWith.NotKnown)
            throw new LedgerRuleException("Pick how this was paid first.");
        if (split is null && expense.CategoryAccountId is null)
            throw new LedgerRuleException("Pick a category account first.");
        // Read the book itself, not the stored flag: business books never post a blank purpose.
        if (string.IsNullOrWhiteSpace(expense.Purpose) && !await settings.IsHouseholdAsync(ct))
            throw new LedgerRuleException("A business expense needs a business purpose first.");
        if (split is not null)
            await EnsureSplitLinesAsync(expense, split, ct);

        var creditAccountId = await CreditAccountForAsync(expense, ct);
        var entryId = split is null
            ? await new PostSimpleEntry(ledger, clock, masker, dispatcher).HandleAsync(
                new PostSimpleEntryCommand(expense.Date, $"Expense: {expense.PaidTo}",
                    expense.CategoryAccountId!.Value, creditAccountId, expense.Amount, expense.Purpose, "local"), ct)
            : await PostSplitEntryAsync(expense, split, creditAccountId, ct);

        if (vendorId is { } linkedVendorId)
            await LinkAsync(linkedVendorId, entryId, PaidByFor(expense.PaidWith), ct);

        // A split posts one debit per category; the row keeps the first, so the expense list and the
        // CPA packet name a category instead of saying none was picked. The entry holds the full detail.
        if (split is not null)
            expense.SetCategory(split[0].CategoryAccountId);
        expense.MarkPosted(entryId);
        await ExpenseTripAudit.ExpensePostedAsync(ledger, clock, expense.Id, entryId, ct);
        await expenses.SaveChangesAsync(ct);
        return new PostExpenseResult(expense.Id, true, entryId, "Posted as a balanced entry.");
    }

    /// <summary>Card payments (business or personal) are Card; cash is BankOrCash; anything else is NotKnown. Never guessed from an account name.</summary>
    internal static PaidBy PaidByFor(PaidWith paidWith) => paidWith switch
    {
        PaidWith.BusinessCard or PaidWith.PersonalCard => PaidBy.Card,
        PaidWith.Cash or PaidWith.DebitOrBank => PaidBy.BankOrCash,
        _ => PaidBy.NotKnown
    };

    /// <summary>Adds the link and its audit row in the same unit of work as the expense post (one shared store).</summary>
    private async Task LinkAsync(Guid vendorId, Guid entryId, PaidBy paidBy, CancellationToken ct)
    {
        if (await vendorPayments.FindByEntryAsync(entryId, ct) is not null)
            throw new VendorPaymentConflictException("That payment is already linked to a vendor.");
        await vendorPayments.AddAsync(VendorPayment.Create(vendorId, entryId, paidBy, clock.UtcNow), ct);
        await VendorPaymentAudit.AppendAsync(ledger, LedgerAction.VendorPaymentLinked, "local", clock.UtcNow, entryId, "vendor payment linked", ct);
    }

    /// <summary>
    /// The split lines must add up to the expense amount and name active expense accounts, or nothing posts.
    /// The same rule the imported statement rows use, so one split behaves the same on both screens.
    /// </summary>
    private async Task EnsureSplitLinesAsync(ExpenseRecord expense, IReadOnlyList<SplitLine> lines, CancellationToken ct)
    {
        if (!SplitStagedRow.LinesMatch(expense.Amount, lines))
            throw new LedgerRuleException("Split lines must equal the expense amount before this expense can post.");
        var accounts = await ledger.GetAccountsAsync(ct);
        foreach (var line in lines)
        {
            var account = accounts.FirstOrDefault(a => a.Id == line.CategoryAccountId)
                ?? throw new LedgerRuleException("That account is not in your chart.");
            if (account.Type != AccountType.Expense)
                throw new LedgerRuleException("An expense can only be filed under an expense account. Pick one from the expense list.");
            if (!account.IsActive)
                throw new LedgerRuleException("That account is not active, so the expense cannot post to it.");
        }
    }

    /// <summary>
    /// One balanced entry: one debit line per category, and one credit line for the whole expense.
    /// The entry itself is built in the ledger namespace, so this feature never holds a period or a posting.
    /// </summary>
    private Task<Guid> PostSplitEntryAsync(ExpenseRecord expense, IReadOnlyList<SplitLine> lines,
        Guid creditAccountId, CancellationToken ct)
    {
        var entryLines = new List<PostSplitEntryLine> { new(creditAccountId, -expense.Amount, expense.Purpose) };
        foreach (var line in lines)
            entryLines.Add(new PostSplitEntryLine(line.CategoryAccountId, line.Amount,
                string.IsNullOrWhiteSpace(line.Memo) ? expense.Purpose : line.Memo));
        return new PostSplitEntry(ledger, clock, masker, dispatcher).HandleAsync(
            new PostSplitEntryCommand(expense.Date, $"Expense: {expense.PaidTo}", entryLines, "local"), ct);
    }

    /// <summary>
    /// The credit side of the entry is the account the person picked on the Expenses screen —
    /// never chosen by name, by order or by type alone. The picked account is looked up again at
    /// posting: it is refused if it is missing, inactive or not the type this expense needs.
    /// BG-236: a business-card expense with no matching statement line posts against the card
    /// payable account the person picked, the same account a card statement import stages its
    /// lines on; the once-only guard in TransferGuard keeps a later statement line from posting
    /// the same money twice.
    /// </summary>
    private async Task<Guid> CreditAccountForAsync(ExpenseRecord expense, CancellationToken ct)
    {
        switch (expense.PaidWith)
        {
            case PaidWith.Cash:
            case PaidWith.PersonalCard:
            case PaidWith.BusinessCard:
            case PaidWith.DebitOrBank:
                if (expense.CreditAccountId is not { } creditAccountId)
                    throw new LedgerRuleException("Pick the account this came out of first.");
                var required = UpdateExpense.RequiredCreditAccountType(expense);
                var accounts = await ledger.GetAccountsAsync(ct);
                var account = accounts.FirstOrDefault(a => a.Id == creditAccountId)
                    ?? throw new LedgerRuleException("That account is not in your chart.");
                if (!account.IsActive)
                    throw new LedgerRuleException("That account is not active, so the expense cannot post to it.");
                if (account.Type != required)
                    throw new LedgerRuleException($"That account is not a {required.ToString().ToLowerInvariant()} account, which is what this expense needs.");
                return creditAccountId;
            default:
                throw new LedgerRuleException("Pick how this was paid first.");
        }
    }
}
