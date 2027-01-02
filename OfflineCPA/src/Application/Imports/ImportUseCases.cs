using Application.Interfaces;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Imports;

public sealed class QueueImport(IImportStore store, IClock clock, IPiiMasker? masker = null)
{
    public async Task<Guid> HandleAsync(Guid documentId, string extension, CancellationToken ct = default, string? fileName = null)
    {
        // No masker, no name: a raw file name can hold a person's name or an account number.
        var name = fileName is null ? null : masker?.Mask(Path.GetFileName(fileName));
        var batch = ImportBatch.Queue(documentId, extension, clock.UtcNow, name is { Length: > 260 } ? name[..260] : name);
        await store.AddBatchAsync(batch, ct);
        await store.SaveChangesAsync(ct);
        return batch.Id;
    }
}

/// <summary>The sign layout a person confirmed. Column names stay with the bank profile.</summary>
public sealed record ConfirmedLayout(AmountLayout AmountLayout, bool DebitsCarryMinus = false,
    string? IndicatorColumn = null, string? MoneyInMarker = null, string? MoneyOutMarker = null,
    BalanceMeaning? BalanceMeaning = null)
{
    /// <summary>TD-183: the file format this layout was made for. Set, it must match the batch's file.</summary>
    public PaperFormat? Format { get; init; }

    /// <summary>TD-183: the Word or HTML table to read. Null reads the first table.</summary>
    public int? TableIndex { get; init; }
}

public sealed record ImportStatementCommand(
    Guid BatchId, Guid BankAccountId, string? BankName, ConfirmedLayout? Layout = null);

public sealed class ImportStatement(
    IImportStore store, IDocumentVault vault, IEnumerable<IStatementImporter> importers, IPiiMasker masker)
{
    private const string ConfirmRefusal = "Confirm how this bank signs amounts first.";

    public const string SwappedSentence =
        "The signs look swapped for this account: the balances only add up with money in and money out turned around. "
        + "Change how this bank signs amounts, or pick the account this file belongs to.";

    /// <summary>Parses one queued batch into staged rows. Nothing here touches the ledger.</summary>
    /// <returns>The number of staged rows.</returns>
    public async Task<int> HandleAsync(ImportStatementCommand command, CancellationToken ct = default)
    {
        vault.EnsureUnlocked();
        var batch = await store.FindBatchAsync(command.BatchId, ct)
            ?? throw new LedgerRuleException("The import batch does not exist.");
        batch.EnsureImportable();
        var accountType = await store.FindAccountTypeAsync(command.BankAccountId, ct)
            ?? throw new LedgerRuleException("The bank account does not exist.");
        var format = Application.Papers.Papers.FormatFromExtension(batch.Extension);
        if (command.Layout?.Format is { } declared && declared != format)
            throw new LedgerRuleException(LayoutMismatchSentence(declared, batch.Extension));
        // A PDF layout is only guessed by the reader, so a person confirms its columns and signs like a CSV.
        var confirmed = batch.Extension is ".csv" or ".pdf";
        var (map, meaning) = confirmed
            ? await ConfirmedCsvMapAsync(command, format ?? PaperFormat.Csv, ct)
            : (TableOnlyMap(command.Layout?.TableIndex), BalanceMeaning.FromAccountType);

        ParsedStatement parsed;
        try
        {
            var importer = importers.FirstOrDefault(i => i.SupportsExtension(batch.Extension));
            await using var content = await vault.OpenReadAsync(batch.DocumentId, batch.Extension, ct);
            if (importer is null || content is null)
                return await FailAsync(batch, "The stored file is missing or its type is not supported.", ct);
            parsed = await importer.ParseAsync(content, map, ct);
        }
        catch (StatementParseException ex)
        {
            return await FailAsync(batch, ex.Message, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not VaultLockedException)
        {
            // Library messages may quote the file, so none of them is kept.
            return await FailAsync(batch, "The file could not be read.", ct);
        }

        if (parsed.Rows.Count == 0)
            return await FailAsync(batch, "No statement rows were found.", ct);

        // A layout saved for this bank may not fit this file. Checked before anything is stored.
        var reading = SignReader.Read(parsed.Rows.Select(r => (r.Amount, r.Balance)).ToList(), meaning, accountType);
        if (reading.SignsSwapped) throw new LedgerRuleException(SwappedSentence);

        // TD-183: the saved layout takes the header names the import read, never a guess the file does not hold.
        if (confirmed && command.Layout is not null)
            await CsvProfiles.ApplyAsync(store, masker, command.BankName!, parsed.AppliedMap ?? map!, confirmed: true, ct,
                command.Layout.BalanceMeaning, format ?? PaperFormat.Csv);

        var rows = parsed.Rows.Select(r => StagedRow.Stage(batch, command.BankAccountId, r.RowNumber, r.Date,
            masker.Mask(r.Description), r.Amount, r.Balance, parsed.IsExperimental && !confirmed)).ToList();

        // Compare with earlier batches only: identical rows inside one file are real.
        var earlier = (await store.GetAccountRowsAsync(command.BankAccountId, rows.Min(r => r.Date), rows.Max(r => r.Date), ct))
            .ToLookup(r => (r.Date, r.Amount));
        foreach (var row in rows.Where(r => earlier[(r.Date, r.Amount)]
                     .Any(e => Application.Expenses.ExpenseMatcher.SameLine(r.Description, e, masker))))
            row.FlagDuplicate();

        batch.RecordBalanceCheck(reading.Check, reading.Meaning, reading.SignsSwapped);
        if (reading.Check == BalanceCheck.Failed) rows.ForEach(r => r.FlagBalanceFailed());

        await store.AddRowsAsync(rows, ct);
        batch.MarkStaged();
        await store.SaveChangesAsync(ct);
        return rows.Count;
    }

    private static string LayoutMismatchSentence(PaperFormat declared, string extension)
        => $"That layout is for a {Label(Application.Papers.Papers.ExtensionOf(declared))} file, so it cannot be used for this "
           + $"{Label(extension)} file. Confirm this file's layout.";

    private static string Label(string extension) => extension.TrimStart('.').ToUpperInvariant();

    /// <summary>A Word or HTML file reads by table only. A CSV layout never applies to it (TD-183).</summary>
    private static CsvColumnMap? TableOnlyMap(int? tableIndex)
        => tableIndex is { } table ? BlankMap with { TableIndex = table } : null;

    /// <summary>The names are left blank so the reader matches them with the same matcher the preview used.</summary>
    internal static readonly CsvColumnMap BlankMap = new(string.Empty, string.Empty, null, null, null, null, null);

    /// <summary>A CSV or PDF file never decides its own signs: a person confirmed them, now or earlier.</summary>
    private async Task<(CsvColumnMap Map, BalanceMeaning Meaning)> ConfirmedCsvMapAsync(ImportStatementCommand command, PaperFormat format, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.BankName)) throw new LedgerRuleException(ConfirmRefusal);
        var profile = await store.FindProfileAsync(masker.Mask(command.BankName.Trim()), format, ct);
        if (command.Layout is not { } layout)
            return profile is { LayoutConfirmed: true }
                ? (CsvProfiles.ToMap(profile), profile.BalanceMeaning)
                : throw new LedgerRuleException(ConfirmRefusal);

        // With no saved profile the blank names are matched by the reader, the same matcher the preview used.
        var columns = profile is not null ? CsvProfiles.ToMap(profile) : BlankMap;
        var map = columns with
        {
            AmountLayout = layout.AmountLayout,
            DebitsCarryMinus = layout.DebitsCarryMinus,
            IndicatorColumn = layout.IndicatorColumn,
            MoneyInMarker = layout.MoneyInMarker,
            MoneyOutMarker = layout.MoneyOutMarker
        };
        return (map, layout.BalanceMeaning ?? profile?.BalanceMeaning ?? BalanceMeaning.FromAccountType);
    }

    private async Task<int> FailAsync(ImportBatch batch, string reason, CancellationToken ct)
    {
        batch.MarkFailed(reason);
        await store.SaveChangesAsync(ct);
        throw new LedgerRuleException(reason);
    }
}

public sealed class SaveCsvProfile(IImportStore store, IPiiMasker masker)
{
    /// <summary>Saving columns never confirms a layout; changing them takes the confirmation back.</summary>
    public async Task HandleAsync(string bankName, CsvColumnMap map, CancellationToken ct = default)
    {
        await CsvProfiles.ApplyAsync(store, masker, bankName, map, confirmed: false, ct);
        await store.SaveChangesAsync(ct);
    }
}

internal static class CsvProfiles
{
    public static CsvColumnMap ToMap(CsvMappingProfile p)
        => new(p.DateColumn, p.DescriptionColumn, p.AmountColumn, p.DebitColumn, p.CreditColumn, p.BalanceColumn,
            p.DateFormat, p.AmountLayout, p.DebitsCarryMinus, p.IndicatorColumn, p.MoneyInMarker, p.MoneyOutMarker);

    /// <summary>Validates, masks and sets the profile. The caller saves.</summary>
    public static async Task ApplyAsync(IImportStore store, IPiiMasker masker, string bankName, CsvColumnMap map,
        bool confirmed, CancellationToken ct, BalanceMeaning? meaning = null, PaperFormat format = PaperFormat.Csv)
    {
        if (meaning is { } m && !Enum.IsDefined(m))
            throw new LedgerRuleException("That balance meaning is not supported.");
        if (string.IsNullOrWhiteSpace(bankName) || string.IsNullOrWhiteSpace(map.Date) || string.IsNullOrWhiteSpace(map.Description))
            throw new LedgerRuleException("A profile needs a bank name, a date column and a description column.");
        var layout = map.AmountLayout
            ?? (string.IsNullOrWhiteSpace(map.Amount) ? AmountLayout.DebitCredit : AmountLayout.Signed);
        if (!Enum.IsDefined(layout))
            throw new LedgerRuleException("That amount layout is not supported.");
        if (layout == AmountLayout.DebitCredit
                ? string.IsNullOrWhiteSpace(map.Debit) || string.IsNullOrWhiteSpace(map.Credit)
                : string.IsNullOrWhiteSpace(map.Amount))
            throw new LedgerRuleException("A profile needs an amount column, or both debit and credit columns.");
        if (layout == AmountLayout.Indicator && (string.IsNullOrWhiteSpace(map.IndicatorColumn)
                || string.IsNullOrWhiteSpace(map.MoneyInMarker) || string.IsNullOrWhiteSpace(map.MoneyOutMarker)
                || map.MoneyInMarker.Trim().Equals(map.MoneyOutMarker.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new LedgerRuleException("An indicator layout needs an indicator column and two different markers.");
        var values = new[]
        {
            map.Date, map.Description, map.Amount, map.Debit, map.Credit, map.Balance, map.DateFormat,
            map.IndicatorColumn, map.MoneyInMarker, map.MoneyOutMarker
        };
        if (values.Any(c => c is not null && (c.Length > 100 || masker.Mask(c) != c)))
            throw new LedgerRuleException("A column name is too long or looks like sensitive data.");

        var name = masker.Mask(bankName.Trim());
        if (name.Length > 100)
            throw new LedgerRuleException("The bank name is too long.");
        var profile = await store.FindProfileAsync(name, format, ct);
        if (profile is null)
        {
            profile = new CsvMappingProfile { BankName = name, Format = format };
            await store.AddProfileAsync(profile, ct);
        }
        profile.DateColumn = map.Date;
        profile.DescriptionColumn = map.Description;
        profile.AmountColumn = map.Amount;
        profile.DebitColumn = map.Debit;
        profile.CreditColumn = map.Credit;
        profile.BalanceColumn = map.Balance;
        profile.DateFormat = map.DateFormat;
        profile.AmountLayout = layout;
        profile.DebitsCarryMinus = map.DebitsCarryMinus;
        profile.IndicatorColumn = map.IndicatorColumn;
        profile.MoneyInMarker = map.MoneyInMarker;
        profile.MoneyOutMarker = map.MoneyOutMarker;
        profile.BalanceMeaning = meaning ?? profile.BalanceMeaning;
        profile.LayoutConfirmed = confirmed;
    }
}

public sealed record PreviewRow(DateOnly Date, string Description, string Direction, decimal Amount);

public sealed record CsvLayoutPreview(
    ConfirmedLayout Layout, BalanceCheck BalanceCheck, bool BalanceBacksIt, IReadOnlyList<PreviewRow> Rows,
    BalanceMeaning BalanceMeaning, string? BalanceMeaningNote,
    IReadOnlyList<ReadColumn> Columns, IReadOnlyList<string> NotImported, int TableCount, int TableIndex);

/// <summary>Proposes a sign layout for one queued CSV batch. Writes nothing.</summary>
public sealed class PreviewCsvLayout(
    IImportStore store, IDocumentVault vault, IEnumerable<IStatementImporter> importers, IPiiMasker masker)
{
    public async Task<CsvLayoutPreview> HandleAsync(Guid batchId, string? bankName, Guid? bankAccountId = null,
        int? tableIndex = null, CancellationToken ct = default)
    {
        vault.EnsureUnlocked();
        var batch = await store.FindBatchAsync(batchId, ct)
            ?? throw new LedgerRuleException("The import batch does not exist.");
        if (batch.Extension is not (".csv" or ".pdf" or ".docx" or ".html" or ".htm"))
            throw new LedgerRuleException("Only a CSV, PDF, Word or HTML batch has a layout to preview.");
        var format = Application.Papers.Papers.FormatFromExtension(batch.Extension) ?? PaperFormat.Csv;
        var profile = string.IsNullOrWhiteSpace(bankName)
            ? null
            : await store.FindProfileAsync(masker.Mask(bankName.Trim()), format, ct);
        var map = profile is null ? null : CsvProfiles.ToMap(profile);
        if (tableIndex is { } table) map = (map ?? ImportStatement.BlankMap) with { TableIndex = table };
        // An unconfirmed profile gives only column names, except for markers nobody can guess.
        var confirmed = profile is { LayoutConfirmed: true };
        if (!confirmed && map is { AmountLayout: not AmountLayout.Indicator })
            map = map with { AmountLayout = null };

        AccountType? accountType = bankAccountId is { } accountId
            ? await store.FindAccountTypeAsync(accountId, ct)
                ?? throw new LedgerRuleException("The bank account does not exist.")
            : null;
        var saved = confirmed ? profile!.BalanceMeaning : BalanceMeaning.FromAccountType;
        var note = saved == BalanceMeaning.FromAccountType && accountType is null
            ? "No bank account was given, so the balance was read as money available."
            : null;

        var parsed = await ParseAsync(batch, map, ct);
        var reading = SignReader.Read(Signed(parsed), saved, accountType);
        var applied = parsed.AppliedMap!;
        if (!confirmed && !reading.Fits && applied.AmountLayout != AmountLayout.Indicator)
        {
            var other = await ParseAsync(batch, applied.AmountLayout switch
            {
                AmountLayout.DebitCredit => applied with { DebitsCarryMinus = !applied.DebitsCarryMinus },
                AmountLayout.Signed => applied with { AmountLayout = AmountLayout.SignedReversed },
                _ => applied with { AmountLayout = AmountLayout.Signed }
            }, ct);
            // BG-305: the printed balances pick the signs; lines above them with no balance keep the check unproven.
            var turned = SignReader.Read(Signed(other), saved, accountType);
            if (turned.PrintedProven) (parsed, reading, applied) = (other, turned, other.AppliedMap!);
        }

        return new CsvLayoutPreview(
            new ConfirmedLayout(applied.AmountLayout!.Value, applied.DebitsCarryMinus, applied.IndicatorColumn,
                applied.MoneyInMarker, applied.MoneyOutMarker, saved) { Format = format, TableIndex = parsed.TableIndex },
            reading.Check,
            reading.Check == BalanceCheck.Passed,
            parsed.Rows.Take(3).Select(r => new PreviewRow(r.Date, masker.Mask(r.Description),
                r.Amount < 0m ? "MoneyOut" : "MoneyIn", Math.Abs(r.Amount))).ToList(),
            reading.Meaning,
            note,
            parsed.Columns.Select(c => new ReadColumn(masker.Mask(c.Header), c.Role)).ToList(),
            parsed.NotImported.Select(h => masker.Mask(h)).ToList(),
            parsed.TableCount,
            parsed.TableIndex);
    }

    private static List<(decimal Amount, decimal? Balance)> Signed(ParsedStatement parsed)
        => parsed.Rows.Select(r => (r.Amount, r.Balance)).ToList();

    private async Task<ParsedStatement> ParseAsync(ImportBatch batch, CsvColumnMap? map, CancellationToken ct)
    {
        try
        {
            var importer = importers.FirstOrDefault(i => i.SupportsExtension(batch.Extension));
            await using var content = await vault.OpenReadAsync(batch.DocumentId, batch.Extension, ct);
            if (importer is null || content is null)
                throw new LedgerRuleException("The stored file is missing or its type is not supported.");
            var parsed = await importer.ParseAsync(content, map, ct);
            return parsed.Rows.Count > 0 ? parsed : throw new LedgerRuleException("No statement rows were found.");
        }
        catch (StatementParseException ex)
        {
            throw new LedgerRuleException(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not LedgerRuleException)
        {
            // Library messages may quote the file, so none of them is kept.
            throw new LedgerRuleException("The file could not be read.");
        }
    }
}
