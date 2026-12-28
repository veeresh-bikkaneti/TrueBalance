using Application.Charts;
using Application.Expenses;
using Application.Ledger;
using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds.Receipt;

/// <summary>
/// The receipt destination: a receipt attaches as proof of payment to the expense it matches
/// (any status, including posted), or to the card line (staged row or posted entry) it matches —
/// and only when the receipt says card or bank; with no match it creates an expense record that
/// still needs a business purpose and a category. Attaching a receipt paper means a receipt is kept.
/// The original stays sealed in the vault.
/// </summary>
public sealed class ReceiptDestination(IExpenseStore expenses, IImportStore imports, ILedgerStore ledger, IClock clock, IPiiMasker? masker = null,
    IBookSettingsStore? settings = null)
    : IPaperKindDestination
{
    public string KindId => ReceiptKind.KindId;

    public async Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, IReadOnlyCollection<int>? skipRows = null,
        CancellationToken ct = default)
    {
        if (kind.Id != ReceiptKind.KindId)
            throw new LedgerRuleException("This kind of paper has no destination yet.");

        var options = PaperOptions.Parse(template.OptionsJson);
        var parsed = records.Select(r => ReceiptKind.Parse(r, options)).ToList();

        var allExpenses = await expenses.ListAsync(ct);
        var stagedRows = new List<StagedRow>();
        foreach (var batch in await imports.GetBatchesAsync(ct))
            stagedRows.AddRange(await imports.GetRowsAsync(batch.Id, ct));
        var from = parsed.Count > 0 ? parsed.Min(p => p.Date).AddDays(-ExpenseMatcher.DateWindowDays) : new DateOnly(1900, 1, 1);
        var to = parsed.Count > 0 ? parsed.Max(p => p.Date).AddDays(ExpenseMatcher.DateWindowDays) : new DateOnly(2100, 1, 1);
        var ledgerLines = await ledger.GetLedgerLinesAsync(from, to, ct);

        var claimedRows = allExpenses.Where(e => e.MatchedStagedRowId is not null).Select(e => e.MatchedStagedRowId!.Value).ToHashSet();
        var claimedEntries = allExpenses.Where(e => e.MatchedEntryId is not null).Select(e => e.MatchedEntryId!.Value).ToHashSet();

        claimedEntries.UnionWith((await ledger.ListBookLinksAsync(ct)).Select(l => l.EntryId));
        var assets = await ledger.AssetAccountIdsAsync(ct);
        var purposeRequired = !await settings.IsHouseholdAsync(ct);
        var added = 0;
        foreach (var (p, index) in parsed.Select((p, i) => (p, i)))
        {
            if (skipRows is not null && skipRows.Contains(index)) continue;

            var existing = ExpenseMatcher.MatchExpense(p.Amount, p.Date, p.PaidTo, allExpenses, masker);
            if (existing is not null)
            {
                existing.AttachReceipt(paper.Id);
                await ExpenseTripAudit.ExpenseChangedAsync(ledger, clock, existing, new[] { "receipt" }, ct);
                await expenses.SaveChangesAsync(ct);
                added++;
                continue;
            }

            var method = p.PaymentMethod.ToLowerInvariant();
            var paidWith = method.Contains("cash") ? PaidWith.Cash
                : method.Contains("debit") || method.Contains("bank") ? PaidWith.DebitOrBank
                : method.Contains("card") ? PaidWith.BusinessCard
                : PaidWith.NotKnown;
            var expense = ExpenseRecord.Stage(p.Date, p.PaidTo, p.Amount, string.Empty, paidWith,
                receiptKept: true, paper.Id, clock.UtcNow, purposeRequired);
            expense.AttachReceipt(paper.Id);

            var row = ExpenseMatcher.MatchStagedRow(paidWith, p.Amount, p.Date, p.PaidTo, stagedRows, claimedRows, masker, assets);
            if (row is not null) expense.AttachToStagedRow(row.Id);
            else
            {
                var line = ExpenseMatcher.MatchLedgerLine(paidWith, p.Amount, p.Date, p.PaidTo, ledgerLines, claimedEntries, masker, assets);
                if (line is not null) expense.AttachToEntry(line.EntryId);
            }

            await ExpenseTripAudit.ExpenseCreatedAsync(ledger, clock, expense, ct);
            await expenses.AddAsync(expense, ct);
            added++;
        }

        return new AddPaperResult("expenses", paper.Id, added);
    }

    /// <summary>BG-219: the paper's rows are on file as expenses (new or attached), so a second Add answers where they went.</summary>
    public async Task<AddPaperResult?> AlreadyDeliveredAsync(PaperRecord paper, CancellationToken ct = default)
        => (await expenses.ListAsync(ct)).Any(e => e.SourcePaperId == paper.Id || e.ReceiptPaperId == paper.Id)
            ? new AddPaperResult("expenses", paper.Id, 0)
            : null;
}
