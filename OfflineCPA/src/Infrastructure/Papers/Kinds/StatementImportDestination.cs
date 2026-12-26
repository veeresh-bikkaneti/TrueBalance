using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds;

/// <summary>
/// The statement destination: confirmed records become an import batch through the
/// existing import store, so Sort and post works unchanged. Duplicate rows are flagged,
/// never dropped.
/// </summary>
public sealed class StatementImportDestination(IImportStore imports, IPiiMasker? masker = null) : IPaperKindDestination
{
    public string KindId => StatementKind.KindId;

    public async Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, IReadOnlyCollection<int>? skipRows = null,
        CancellationToken ct = default)
    {
        if (kind.Id != StatementKind.KindId)
            throw new LedgerRuleException("This kind of paper has no destination yet.");
        if (bankAccountId is null || bankAccountId == Guid.Empty)
            throw new LedgerRuleException(StatementKind.NoBankAccountSentence);
        if (!await imports.AccountExistsAsync(bankAccountId.Value, ct))
            throw new LedgerRuleException("The bank account does not exist.");

        var options = PaperOptions.Parse(template.OptionsJson);
        var extension = Application.Papers.Papers.ExtensionOf(paper.Format);
        var batch = ImportBatch.Queue(paper.Id, extension, DateTime.UtcNow);
        await imports.AddBatchAsync(batch, ct);

        var parsed = records.Select(r => StatementKind.Parse(r, options)).ToList();
        var rows = parsed.Select((r, i) => StagedRow.Stage(batch, bankAccountId.Value, i + 1, r.Date,
            r.Description, r.Amount, r.Balance, isExperimental: false)).ToList();

        var earlier = new List<StagedRow>();
        foreach (var b in await imports.GetBatchesAsync(ct))
        {
            if (b.Id == batch.Id) continue;
            earlier.AddRange(await imports.GetRowsAsync(b.Id, ct));
        }
        var existing = earlier.ToLookup(r => (r.Date, r.Amount));
        foreach (var row in rows)
            if (existing[(row.Date, row.Amount)].Any(e => Application.Expenses.ExpenseMatcher.SameLine(row.Description, e, masker)))
                row.FlagDuplicate();

        var meaning = RunningBalance.Resolve(options.Meaning,
            await imports.FindAccountTypeAsync(bankAccountId.Value, ct));
        var check = RunningBalance.Check(parsed.Select(r => (r.Amount, r.Balance)).ToList(), meaning);
        var other = meaning == BalanceMeaning.Owed ? BalanceMeaning.Available : BalanceMeaning.Owed;
        batch.RecordBalanceCheck(check, meaning,
            check == Domain.Enums.BalanceCheck.Failed
            && RunningBalance.Check(parsed.Select(r => (r.Amount, r.Balance)).ToList(), other)
                == Domain.Enums.BalanceCheck.Passed);
        if (check == Domain.Enums.BalanceCheck.Failed) rows.ForEach(r => r.FlagBalanceFailed());

        await imports.AddRowsAsync(rows, ct);
        batch.MarkStaged();
        await imports.SaveChangesAsync(ct);
        return new AddPaperResult("import", batch.Id, rows.Count);
    }

    /// <summary>BG-219: the batch this paper's live rows sit in, or null when none are on file.</summary>
    public async Task<AddPaperResult?> AlreadyDeliveredAsync(PaperRecord paper, CancellationToken ct = default)
    {
        foreach (var batch in await imports.GetBatchesAsync(ct))
        {
            if (batch.DocumentId != paper.Id) continue;
            if ((await imports.GetRowsAsync(batch.Id, ct)).Count > 0)
                return new AddPaperResult("import", batch.Id, 0);
        }
        return null;
    }
}
