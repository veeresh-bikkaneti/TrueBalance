using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Imports;

/// <summary>What the Sort screen needs to know about a staged batch's amount direction.</summary>
public sealed record StagedDirectionDto(bool Applies, string? Direction);

/// <summary>The direction choice the person picks for an unsigned Amount column.</summary>
public sealed record AmountDirectionRequest(string? Choice);

/// <summary>
/// BG-244: the rule behind the unsigned-amount warning on a staged paper batch. The paper flow
/// always stages its batch, so the queued-CSV warning never fired on the real path; this reads
/// the same condition from the paper's own masked table and template: one signed Amount column
/// whose cells carry no sign at all, and live rows that all read one way.
/// </summary>
internal static class StagedDirectionRule
{
    /// <returns>"MoneyIn" or "MoneyOut" when the warning applies, null when it does not.</returns>
    public static async Task<string?> DirectionOfAsync(IImportStore imports, IPaperStore papers,
        IPaperTemplateStore templates, Guid batchId, CancellationToken ct)
    {
        var batch = await imports.FindBatchAsync(batchId, ct);
        if (batch is null || batch.Status != ImportBatchStatus.Staged) return null;
        var paper = await papers.FindAsync(batch.DocumentId, ct);
        if (paper?.TemplateId is not { } templateId) return null;
        var template = await templates.FindAsync(templateId, ct);
        if (template is null) return null;
        var table = Application.Papers.Papers.DeserializeModel(paper.MaskedModelJson)?.Tables
            .OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        if (table is null) return null;

        var options = PaperOptions.Parse(template.OptionsJson);
        // Only one signed Amount column can be unsigned; debit/credit and indicator layouts
        // carry their own direction.
        if (options.Layout is not (AmountLayout.Signed or AmountLayout.SignedReversed)) return null;
        var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
        if (!map.TryGetValue("amount", out var amountEntry)
            || amountEntry?.ResolveColumn(table.Headers) is not { } column)
            return null;

        foreach (var row in table.Rows)
        {
            var cell = column < row.Count ? row[column].Text.Trim() : string.Empty;
            if (cell.Length == 0) continue;
            // A sign anywhere in the column means the file states its own direction.
            if (cell.StartsWith('-') || cell.StartsWith('+') || cell.StartsWith('(')
                || cell.EndsWith('-') || cell.EndsWith(')'))
                return null;
        }

        var rows = await imports.GetRowsAsync(batchId, ct);
        var signs = rows.Where(r => r.Amount != 0m).Select(r => Math.Sign(r.Amount)).Distinct().ToList();
        if (signs.Count != 1) return null;
        return signs[0] > 0 ? "MoneyIn" : "MoneyOut";
    }
}

/// <summary>BG-244: reads whether a staged paper batch waits for the direction pick. Writes nothing.</summary>
public sealed class GetStagedAmountDirection(IImportStore imports, IPaperStore papers, IPaperTemplateStore templates)
{
    public async Task<StagedDirectionDto> HandleAsync(Guid batchId, CancellationToken ct = default)
    {
        var direction = await StagedDirectionRule.DirectionOfAsync(imports, papers, templates, batchId, ct);
        return new StagedDirectionDto(direction is not null, direction);
    }
}

/// <summary>
/// BG-244: applies the person's direction pick to a staged paper batch whose Amount column
/// carries no signs. The rows are restated (never re-parsed: an unsigned column reads the same
/// under both signed layouts up to the sign), the duplicate and balance flags are judged again
/// under the new amounts, and a batch with a posted row refuses — posted entries are reversed
/// first, never rewritten.
/// </summary>
public sealed class ApplyStagedAmountDirection(IImportStore imports, IPaperStore papers, IPaperTemplateStore templates)
{
    public async Task<int> HandleAsync(Guid batchId, string? choice, CancellationToken ct = default)
    {
        var batch = await imports.FindBatchAsync(batchId, ct)
            ?? throw new LedgerRuleException("The import batch does not exist.");
        if (batch.Status != ImportBatchStatus.Staged)
            throw new LedgerRuleException("Only a staged batch has a direction to confirm.");
        if (choice is not ("out" or "in" or "kept"))
            throw new LedgerRuleException("Pick one of the listed directions.");
        if (await StagedDirectionRule.DirectionOfAsync(imports, papers, templates, batchId, ct) is null)
            throw new LedgerRuleException("This batch's amount column already carries its own signs.");

        var rows = await imports.GetRowsAsync(batchId, ct);
        var standing = rows.Count(r => r.Status == StagedRowStatus.Posted);
        if (standing > 0)
            throw new LedgerRuleException(
                $"Reverse the posted entries from this batch first. Rows still posted: {standing}.");

        if (choice != "kept")
        {
            foreach (var row in rows)
                row.RestateAmount(choice == "out" ? -Math.Abs(row.Amount) : Math.Abs(row.Amount));
            await RestateFlagsAsync(batch, rows, ct);
        }
        await imports.SaveChangesAsync(ct);
        return rows.Count;
    }

    /// <summary>The flags staged under the old signs are judged again under the new amounts.</summary>
    private async Task RestateFlagsAsync(ImportBatch batch, IReadOnlyList<StagedRow> rows, CancellationToken ct)
    {
        // Duplicates are judged against the other batches, never inside this one.
        var earlier = new List<StagedRow>();
        foreach (var other in await imports.GetBatchesAsync(ct))
        {
            if (other.Id == batch.Id) continue;
            earlier.AddRange(await imports.GetRowsAsync(other.Id, ct));
        }
        var existing = earlier.Select(r => (r.Date, r.Amount, r.MatchKey)).ToHashSet();
        foreach (var row in rows)
        {
            if (existing.Contains((row.Date, row.Amount, row.MatchKey))) row.FlagDuplicate();
            else row.ClearDuplicate();
        }

        var paper = await papers.FindAsync(batch.DocumentId, ct);
        var template = paper?.TemplateId is { } templateId ? await templates.FindAsync(templateId, ct) : null;
        var options = template is null ? PaperOptions.Default : PaperOptions.Parse(template.OptionsJson);
        var accountType = rows.Count > 0 ? await imports.FindAccountTypeAsync(rows[0].BankAccountId, ct) : null;
        var meaning = RunningBalance.Resolve(options.Meaning, accountType);
        var signed = rows.Select(r => (r.Amount, r.Balance)).ToList();
        var check = RunningBalance.Check(signed, meaning);
        var other1 = meaning == BalanceMeaning.Owed ? BalanceMeaning.Available : BalanceMeaning.Owed;
        batch.RecordBalanceCheck(check, meaning,
            check == BalanceCheck.Failed && RunningBalance.Check(signed, other1) == BalanceCheck.Passed);
        foreach (var row in rows)
            row.SetBalanceCheckFailed(check == BalanceCheck.Failed);
    }
}
