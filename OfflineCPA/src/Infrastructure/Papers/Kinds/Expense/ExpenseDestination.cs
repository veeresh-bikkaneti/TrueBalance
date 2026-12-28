using Application.Charts;
using Application.Expenses;
using Application.Ledger;
using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds.Expense;

/// <summary>
/// The expense report destination: confirmed rows become expense records. Only a business-card
/// row is matched against staged statement rows and posted ledger lines (same amount, date within
/// 3 days, payee similar), and a line already claimed by another expense is skipped; a match attaches
/// the expense to that line instead of creating a second entry. Cash, personal-card and not-known
/// rows never match and post their own entry once the person picks the account. A row already in
/// Expenses (same date, amount and paid to) is skipped. A receipt is kept only when the paper says so.
/// </summary>
public sealed class ExpenseDestination(IExpenseStore expenses, IImportStore imports, ILedgerStore ledger, IClock clock, IPiiMasker? masker = null,
    IBookSettingsStore? settings = null)
    : IPaperKindDestination
{
    public string KindId => ExpenseReportKind.KindId;

    public async Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, IReadOnlyCollection<int>? skipRows = null,
        CancellationToken ct = default)
    {
        if (kind.Id != ExpenseReportKind.KindId)
            throw new LedgerRuleException("This kind of paper has no destination yet.");

        var options = PaperOptions.Parse(template.OptionsJson);
        var parsed = records.Select(r => ExpenseReportKind.Parse(r, options)).ToList();

        var stagedRows = new List<StagedRow>();
        foreach (var batch in await imports.GetBatchesAsync(ct))
            stagedRows.AddRange(await imports.GetRowsAsync(batch.Id, ct));
        var from = parsed.Count > 0 ? parsed.Min(p => p.Date).AddDays(-ExpenseMatcher.DateWindowDays) : new DateOnly(1900, 1, 1);
        var to = parsed.Count > 0 ? parsed.Max(p => p.Date).AddDays(ExpenseMatcher.DateWindowDays) : new DateOnly(2100, 1, 1);
        var ledgerLines = await ledger.GetLedgerLinesAsync(from, to, ct);

        var existing = await expenses.ListAsync(ct);
        var claimedRows = existing.Where(e => e.MatchedStagedRowId is not null).Select(e => e.MatchedStagedRowId!.Value).ToHashSet();
        var claimedEntries = existing.Where(e => e.MatchedEntryId is not null).Select(e => e.MatchedEntryId!.Value).ToHashSet();

        claimedEntries.UnionWith((await ledger.ListBookLinksAsync(ct)).Select(l => l.EntryId));
        var assets = await ledger.AssetAccountIdsAsync(ct);
        var purposeRequired = !await settings.IsHouseholdAsync(ct);
        var added = 0;
        foreach (var (p, index) in parsed.Select((p, i) => (p, i)))
        {
            if (skipRows is not null && skipRows.Contains(index)) continue;

            var expense = ExpenseRecord.Stage(p.Date, p.PaidTo, p.Amount, p.Purpose, p.PaidWith,
                p.ReceiptKnown && p.ReceiptKept, paper.Id, clock.UtcNow, purposeRequired);

            var row = ExpenseMatcher.MatchStagedRow(p.PaidWith, p.Amount, p.Date, p.PaidTo, stagedRows, claimedRows, masker, assets);
            if (row is not null)
            {
                expense.AttachToStagedRow(row.Id);
            }
            else
            {
                var line = ExpenseMatcher.MatchLedgerLine(p.PaidWith, p.Amount, p.Date, p.PaidTo, ledgerLines, claimedEntries, masker, assets);
                if (line is not null) expense.AttachToEntry(line.EntryId);
            }

            // The audit row joins the store's one save, so the expense and its row land together.
            await ExpenseTripAudit.ExpenseCreatedAsync(ledger, clock, expense, ct);
            await expenses.AddAsync(expense, ct);
            added++;
        }

        return new AddPaperResult("expenses", paper.Id, added);
    }

    /// <summary>BG-219: the paper's rows are on file as expenses, so a second Add answers where they went.</summary>
    public async Task<AddPaperResult?> AlreadyDeliveredAsync(PaperRecord paper, CancellationToken ct = default)
        => (await expenses.ListAsync(ct)).Any(e => e.SourcePaperId == paper.Id)
            ? new AddPaperResult("expenses", paper.Id, 0)
            : null;
}
