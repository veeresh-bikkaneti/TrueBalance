using Application.Imports;
using Application.Interfaces;
using Application.Recurring;
using Application.Vendors;

using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Domain.Pii;

namespace Application.Ledger;

public sealed record PostStagedRowCommand(
    Guid RowId, Guid CategoryAccountId, bool AllowDuplicate, bool Reviewed, string LocalUserId, Guid? VendorId = null,
    bool AllowSecondTransfer = false);

/// <summary>Turns one staged row into one balanced entry: bank account against the chosen category.
/// A money-out row with a vendor picked links the new entry to that vendor in the same unit of work.</summary>
public sealed class PostStagedRow(IImportStore imports, ILedgerStore ledger, IExpenseStore expenses, IClock clock, IVendorPaymentStore vendorPayments, IVendorStore vendors, IPiiMasker? masker = null, IRecurringStore? recurring = null)
{
    public async Task<Guid> HandleAsync(PostStagedRowCommand command, CancellationToken ct = default)
    {
        var row = await imports.FindRowAsync(command.RowId, ct)
            ?? throw new LedgerRuleException("The staged row does not exist.");
        // A link always points at a real vendor: refuse before posting anything.
        if (command.VendorId is { } vid && await vendors.FindAsync(vid, ct) is null)
            throw new VendorNotFoundException();
        row.EnsureCanPost(command.AllowDuplicate, command.Reviewed);
        if (command.CategoryAccountId == row.BankAccountId
            || !await imports.AccountExistsAsync(command.CategoryAccountId, ct))
            throw new LedgerRuleException("Pick an existing category account other than the bank account.");
        if (row.Amount == 0m)
            throw new LedgerRuleException("A zero amount row cannot be posted.");
        if (!command.AllowSecondTransfer)
        {
            var (rows, lines, allExpenses, links) = await TransferGuard.LoadAsync(imports, ledger, expenses, ct);
            TransferGuard.EnsureFirstSide(row, new[] { command.CategoryAccountId }, rows, lines, allExpenses, masker, links);
        }
        await ledger.EnsureOpenForDateAsync(row.Date, ct);
        var period = await ledger.ForDateAsync(row.Date, ct);

        // Positive amounts are debits: money in debits the bank account.
        var memo = row.Description.Length == 0 ? "Imported statement row" : row.Description;
        // Both ledger use cases run against one buffered store, so the draft, the
        // post and the row are saved together or not at all. The dispatcher is built
        // here (not injected) because it must write through that same buffered store.
        var once = new SingleSaveLedger(ledger);
        var dispatcher = new DomainEventDispatcher(once);
        var entryId = await new CreateDraftEntry(once, clock, new AlreadyMasked(), dispatcher).HandleAsync(new CreateDraftEntryCommand(row.Date, memo, period.Id,
            new[]
            {
                new DraftPostingLine(row.BankAccountId, row.Amount, null),
                new DraftPostingLine(command.CategoryAccountId, -row.Amount, null)
            }, command.LocalUserId), ct);

        await new PostEntry(once, clock, new AlreadyMasked(), dispatcher).HandleAsync(new PostEntryCommand(entryId, command.LocalUserId), ct);
        row.MarkPosted(entryId, command.CategoryAccountId, clock.UtcNow);
        // Money out (a negative row) can pay a vendor; money in never links.
        if (command.VendorId is { } vendorId && row.Amount < 0m)
        {
            var payment = VendorPayment.Create(vendorId, entryId, PaidBy.NotKnown, clock.UtcNow);
            await vendorPayments.AddAsync(payment, ct);
            await VendorPaymentAudit.AppendAsync(once, LedgerAction.VendorPaymentLinked, command.LocalUserId,
                clock.UtcNow, entryId, "vendor payment linked", ct);
        }

        if (recurring is not null && !string.IsNullOrWhiteSpace(row.Description))
            await CategoryRules.UpsertLearnedAsync(recurring, row.Description, row.Amount > 0m,
                command.CategoryAccountId, row.BankAccountId, clock.UtcNow, ct);

        await ledger.SaveChangesAsync(ct);
        return entryId;
    }
}

/// <summary>
/// A staged description went through the masker when it was imported. A second pass
/// can read digits inside a token's fingerprint as an account number, so this one
/// hands the text through unchanged.
/// </summary>
internal sealed class AlreadyMasked : IPiiMasker
{
    public string Mask(string text) => text;

    public PiiMaskingResult MaskDetailed(string text) => new(text, []);

    public void Reload() { }
}

/// <summary>Holds back saves and finds the entry that is not saved yet.</summary>
internal sealed class SingleSaveLedger(ILedgerStore inner) : ILedgerStore
{
    public Task<IReadOnlyList<Domain.Entities.BookLink>> ListBookLinksAsync(CancellationToken ct = default) => inner.ListBookLinksAsync(ct);
    private JournalEntry? _added;

    public Task AddEntryAsync(JournalEntry entry, CancellationToken ct = default)
    {
        _added = entry;
        return inner.AddEntryAsync(entry, ct);
    }

    public Task<JournalEntry?> FindEntryAsync(Guid id, CancellationToken ct = default)
        => _added?.Id == id ? Task.FromResult<JournalEntry?>(_added) : inner.FindEntryAsync(id, ct);

    public Task<Period?> FindPeriodAsync(Guid id, CancellationToken ct = default)
        => inner.FindPeriodAsync(id, ct);

    public Task<Period?> FindPeriodForDateAsync(DateOnly date, CancellationToken ct = default)
        => inner.FindPeriodForDateAsync(date, ct);

    public Task<IReadOnlyList<Period>> ListPeriodsAsync(CancellationToken ct = default)
        => inner.ListPeriodsAsync(ct);
    public Task<DateOnly?> FindLockedThroughAsync(CancellationToken ct = default)
        => inner.FindLockedThroughAsync(ct);

    public Task AddPeriodAsync(Period period, CancellationToken ct = default)
        => inner.AddPeriodAsync(period, ct);

    public Task<IReadOnlyList<AccountBalance>> GetAccountBalancesAsync(CancellationToken ct = default)
        => inner.GetAccountBalancesAsync(ct);

    public Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default)
        => inner.GetAccountsAsync(ct);

    public Task<IReadOnlyList<LedgerLine>> GetLedgerLinesAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
        => inner.GetLedgerLinesAsync(from, to, ct);

    public Task AppendAuditAsync(LedgerAuditRecord record, CancellationToken ct = default)
        => inner.AppendAuditAsync(record, ct);

    public Task<IReadOnlyList<LedgerAuditRecord>> GetAuditRecordsAsync(IReadOnlyList<LedgerAction> actions, int take, CancellationToken ct = default)
        => inner.GetAuditRecordsAsync(actions, take, ct);

    public Task<IReadOnlyDictionary<LedgerAction, int>> CountAuditRecordsByActionAsync(IReadOnlyList<LedgerAction> actions, CancellationToken ct = default)
        => inner.CountAuditRecordsByActionAsync(actions, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}
