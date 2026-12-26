using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Application.Interfaces;
using Application.Ledger;
using Application.Papers.Model;
using Application.Papers.Ports;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Papers;

/// <summary>One in-memory form file, as the host keeps form bodies in memory.</summary>
public sealed record PaperUpload(Stream Content, long Length, string FileName, string? ContentType);

/// <summary>Inbox row for the list endpoint.</summary>
public sealed record PaperInboxRow(
    Guid Id, string FileName, PaperFormat Format,
    PaperStageState Read, PaperStageState Mask, PaperStageState Identify, PaperStageState Layout, PaperStageState Ready,
    string? SuggestedKindId, int SuggestedScore, string? MatchedTemplateName, string Status, string? ErrorMessage,
    bool LeftOutOnPurpose = false, string? KindId = null, string? LeftOutReason = null);

public sealed record PaperFieldDto(string Name, bool Needed, string Meaning, string Type);

public sealed record PaperSuggestionDto(string KindId, string DisplayName, bool Enabled, int Score,
    IReadOnlyList<string> Evidence, string DestinationLabel, IReadOnlyList<PaperFieldDto> Fields,
    IReadOnlyDictionary<string, FieldMapEntry?> GuessedMap);

public sealed record PaperPreviewDto(
    IReadOnlyList<PaperLine> Lines, IReadOnlyList<PaperTableDto> Tables, IReadOnlyList<string> Warnings,
    IReadOnlyList<PaperSuggestionDto> Suggestions, string? RowCountNotice = null);

public sealed record PaperTableDto(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<PaperCell>> Rows);

/// <summary>
/// The check screen's data. <paramref name="Refusal"/> is BG-186: the exact sentence Add would
/// refuse this paper with, or null when Add would go ahead, so a paper that will fail never shows Ready.
/// </summary>
public sealed record PaperReviewDto(
    string TemplateName, bool MatchedTemplate, IReadOnlyList<KindRecord> Records,
    IReadOnlyList<PaperCheck> Checks, int AddCount, string DestinationLabel, string PrimaryLabel,
    IReadOnlyList<string?> RowNotes, string? Refusal = null, IReadOnlyList<NotReadLine>? NotRead = null,
    Guid? TemplateId = null, IReadOnlyList<string>? MappedColumns = null);

/// <summary>
/// Stores each dropped file in the vault through the existing upload path, then runs
/// Read and Mask. The masked neutral model is all that is ever stored on the record;
/// originals stay sealed in the vault. A file whose content matches an earlier inbox
/// paper is stored but flagged Duplicate, naming the earlier file, so a second drop of
/// the same paper cannot silently build a second batch.
/// </summary>
public sealed class IngestPapers(
    IDocumentVault vault, IEnumerable<IPaperReader> readers, IPiiMasker masker, IPaperStore papers, IClock clock)
{
    public async Task<IReadOnlyList<Guid>> HandleAsync(IReadOnlyList<PaperUpload> files, CancellationToken ct = default)
    {
        vault.EnsureUnlocked();
        var ids = new List<Guid>();
        // Papers stored earlier in this same call: the store cannot list them before SaveChanges.
        var ingested = new List<(string Hash, PaperRecord Paper)>();
        foreach (var file in files)
        {
            await using var content = file.Content;
            // Buffer once so the content can be hashed before it is sealed in the vault.
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            using var replay = new MemoryStream(bytes);
            var stored = await vault.SaveAsync(replay, file.Length, file.FileName, file.ContentType, ct);
            var paper = new PaperRecord
            {
                Id = stored.Id,
                FileName = masker.Mask(Path.GetFileName(file.FileName)),
                Format = Papers.FormatFromExtension(stored.Extension) ?? PaperFormat.Text,
                CreatedUtc = clock.UtcNow
            };

            // The same content dropped twice is a double-posting risk: the row is still read
            // and masked like any other, but the inbox flags it and names the earlier file.
            var duplicateOf = await FindDuplicateAsync(papers, vault, hash, ingested, ct);
            ingested.Add((hash, paper));
            var reader = readers.FirstOrDefault(r => r.SupportsExtension(stored.Extension));
            if (reader is null || Papers.FormatFromExtension(stored.Extension) is null)
            {
                paper.ReadStage = PaperStageState.Failed;
                paper.Status = "Can't read";
                paper.ErrorMessage = "That file type is not supported yet.";
                await papers.AddAsync(paper, ct);
                ids.Add(paper.Id);
                continue;
            }

            PaperDocument document;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                await using var stream = await vault.OpenReadAsync(stored.Id, stored.Extension, ct)
                                           ?? throw new PaperReadException("The stored file is missing.");
                document = await reader.ReadAsync(stream, stored.Extension, timeout.Token);
                paper.ReadStage = PaperStageState.Done;
            }
            catch (PaperReadException ex)
            {
                paper.ReadStage = PaperStageState.Failed;
                paper.Status = "Can't read";
                paper.ErrorMessage = ex.Message;
                await papers.AddAsync(paper, ct);
                ids.Add(paper.Id);
                continue;
            }
            catch (OperationCanceledException)
            {
                paper.ReadStage = PaperStageState.Failed;
                paper.Status = "Can't read";
                paper.ErrorMessage = "Reading took too long and was stopped.";
                await papers.AddAsync(paper, ct);
                ids.Add(paper.Id);
                continue;
            }

            var masked = MaskModel(document, masker);
            paper.MaskStage = PaperStageState.Done;
            paper.MaskedModelJson = Papers.SerializeModel(masked);
            paper.IdentifyStage = PaperStageState.NeedsYou;
            paper.Status = "Needs you";
            if (duplicateOf is not null)
            {
                // Flag it before anyone builds a second batch from the same content. The bool
                // survives every later step; the status word is what the inbox shows (BG-182).
                paper.IsDuplicate = true;
                paper.Status = "Duplicate";
                paper.ErrorMessage = $"Same content as {duplicateOf.FileName}.";
            }
            await papers.AddAsync(paper, ct);
            ids.Add(paper.Id);
        }

        await papers.SaveChangesAsync(ct);
        return ids;
    }

    /// <summary>
    /// The earliest earlier inbox paper whose stored content hashes the same, or null.
    /// Each stored paper is read back through the vault and hashed; the inbox is small.
    /// Papers from this same call are compared by the hash taken at ingest, because the
    /// store cannot list them before SaveChanges.
    /// </summary>
    private static async Task<PaperRecord?> FindDuplicateAsync(
        IPaperStore papers, IDocumentVault vault, string hash,
        List<(string Hash, PaperRecord Paper)> ingested, CancellationToken ct)
    {
        var candidates = new List<(DateTime CreatedUtc, string Hash, PaperRecord Paper)>();
        candidates.AddRange(ingested.Select(e => (e.Paper.CreatedUtc, e.Hash, e.Paper)));
        var seen = ingested.Select(e => e.Paper.Id).ToHashSet();
        foreach (var existing in await papers.ListAsync(ct))
        {
            if (seen.Contains(existing.Id))
                continue;
            // BG-220: a .qfx file is stored under .qfx but its format reads back as ofx, whose
            // canonical extension is .ofx. Without the second try its bytes are never found and
            // a second copy of the same statement gets no duplicate badge.
            var stream = await vault.OpenReadAsync(existing.Id, Papers.ExtensionOf(existing.Format), ct)
                         ?? (existing.Format == PaperFormat.Ofx
                             ? await vault.OpenReadAsync(existing.Id, ".qfx", ct)
                             : null);
            if (stream is null)
                continue;
            candidates.Add((existing.CreatedUtc, Convert.ToHexString(SHA256.HashData(stream)), existing));
        }

        foreach (var candidate in candidates.OrderBy(c => c.CreatedUtc))
            if (candidate.Hash == hash)
                return candidate.Paper;
        return null;
    }

    /// <summary>Masks every text in the neutral model, headers included. Originals stay sealed in the vault.</summary>
    public static PaperDocument MaskModel(PaperDocument document, IPiiMasker masker)
        => document with
        {
            Lines = document.Lines.Select(l => l with { Text = masker.Mask(l.Text) }).ToList(),
            Tables = document.Tables.Select(t => t with
            {
                Headers = t.Headers.Select(h => masker.Mask(h)).ToList(),
                Rows = t.Rows.Select(row => (IReadOnlyList<PaperCell>)row
                    .Select(c => c with { Text = masker.Mask(c.Text) }).ToList()).ToList(),
                SkippedAbove = t.SkippedAbove.Select(row => (IReadOnlyList<PaperCell>)row
                    .Select(c => c with { Text = masker.Mask(c.Text) }).ToList()).ToList(),
                BalanceLines = t.BalanceLines.Select(row => (IReadOnlyList<PaperCell>)row
                    .Select(c => c with { Text = masker.Mask(c.Text) }).ToList()).ToList()
            }).ToList()
        };
}

public sealed class GetPaperInbox(IPaperStore papers, IPaperTemplateStore templates)
{
    public async Task<IReadOnlyList<PaperInboxRow>> HandleAsync(CancellationToken ct = default)
    {
        var list = await papers.ListAsync(ct);
        var rows = new List<PaperInboxRow>();
        foreach (var p in list.OrderByDescending(p => p.CreatedUtc))
        {
            string? templateName = null;
            if (p.TemplateId is { } tid)
                templateName = (await templates.FindAsync(tid, ct))?.Name;
            rows.Add(new PaperInboxRow(p.Id, p.FileName, p.Format, p.ReadStage, p.MaskStage, p.IdentifyStage,
                p.LayoutStage, p.ReadyStage, p.SuggestedKindId, p.SuggestedScore, templateName, p.Status, p.ErrorMessage,
                p.LeftOutOnPurpose, p.KindId, p.LeftOutReason));
        }
        return rows;
    }
}

/// <summary>
/// BG-179 backend half and BG-228: the person says a paper is left out on purpose, with a short
/// required reason. The flag and reason are stored on the paper, so InboxRule.IsUnimported counts
/// it as handled on the server too: Home can reach "Ready for your CPA", and the year close needs
/// no allow-unimported override for it. An audit row records the decision. Putting the paper back
/// is refused while any year is locked, so a closed year cannot change.
/// </summary>
public sealed class SetPaperLeftOut(IPaperStore papers, ILedgerStore ledger, IClock clock, IPiiMasker masker)
{
    private const string LocalUser = "local";

    public async Task<PaperRecord> HandleAsync(Guid id, bool leftOut, string? reason, CancellationToken ct = default)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        if (leftOut)
        {
            if (string.IsNullOrWhiteSpace(reason))
                throw new LedgerRuleException("Give a short reason for leaving this paper out.");
            paper.LeftOutOnPurpose = true;
            paper.LeftOutReason = masker.Mask(reason.Trim());
            paper.Status = "Left out";
            // BG-161: the audit row carries structured words only, never the free-text reason.
            await ledger.AppendAuditAsync(LedgerAuditRecord.For(
                LedgerAction.PaperLeftOut, LedgerAction.PaperLeftOut.ToEventName(), LocalUser, clock.UtcNow,
                details: "paper left out of the books on purpose"), ct);
        }
        else
        {
            // BG-228: a paper comes back only while the books are open, so a closed year cannot change.
            await ledger.EnsureNoYearLockedAsync(ct);
            paper.LeftOutOnPurpose = false;
            paper.LeftOutReason = null;
            paper.Status = paper.IsDuplicate ? "Duplicate" : "Needs you";
            await ledger.AppendAuditAsync(LedgerAuditRecord.For(
                LedgerAction.PaperPutBack, LedgerAction.PaperPutBack.ToEventName(), LocalUser, clock.UtcNow,
                details: "paper put back in the inbox"), ct);
        }
        await papers.SaveChangesAsync(ct);
        await ledger.SaveChangesAsync(ct);
        return paper;
    }
}

public sealed class GetPaperPreview(IPaperStore papers, IEnumerable<IPaperKind> kinds)
{
    private const int BothFitScore = 60;
    private const int UnsureScore = 90;

    public async Task<PaperPreviewDto> HandleAsync(Guid id, int rows, CancellationToken ct = default)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        var model = Papers.DeserializeModel(paper.MaskedModelJson)
            ?? throw new LedgerRuleException("That paper could not be read.");
        var take = Math.Clamp(rows, 1, 100);
        var table = model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var headers = table?.Headers ?? (IReadOnlyList<string>)Array.Empty<string>();
        var suggestions = kinds.Select(k =>
        {
            var s = k.Score(model);
            return new PaperSuggestionDto(k.Id, k.DisplayName, k.Enabled, s.Score, s.Evidence, k.DestinationLabel,
                k.Fields.Select(f => new PaperFieldDto(f.Name, f.Needed, f.Meaning, f.Type.ToString())).ToList(),
                k.GuessMap(headers));
        }).OrderByDescending(s => s.Score).ToList();
        // Two kinds that both fit means nobody is sure yet, so the screen must not say 100%.
        if (suggestions.Count(s => s.Score >= BothFitScore) > 1)
            suggestions = suggestions.Select(s => s with { Score = Math.Min(s.Score, UnsureScore) }).ToList();
        if (paper.SuggestedKindId is null && suggestions.Count > 0)
        {
            paper.SuggestedKindId = suggestions[0].KindId;
            paper.SuggestedScore = suggestions[0].Score;
            paper.SuggestedEvidenceJson = JsonSerializer.Serialize(suggestions[0].Evidence);
            await papers.SaveChangesAsync(ct);
        }

        // BG-189: when the preview truncates rows, say so. Never show 12 of 13 silently.
        string? rowCountNotice = null;
        var totalRows = table?.Rows.Count ?? model.Lines.Count;
        if (totalRows > take)
            rowCountNotice = $"Showing {take} of {totalRows} rows. Narrow the file or raise the row limit to see the rest.";

        return new PaperPreviewDto(
            model.Lines.Take(take).ToList(),
            model.Tables.Select(t => new PaperTableDto(t.Headers, t.Rows.Take(take).ToList())).ToList(),
            model.Warnings,
            suggestions,
            rowCountNotice);
    }
}

/// <summary>The person confirms the kind; a matched confirmed template skips the layout step.</summary>
public sealed class SetPaperKind(IPaperStore papers, IPaperTemplateStore templates, IEnumerable<IPaperKind> kinds,
    IPiiMasker masker)
{
    public async Task<PaperRecord> HandleAsync(Guid id, string kindId, CancellationToken ct = default)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        var kind = kinds.FirstOrDefault(k => k.Id == kindId && k.Enabled)
            ?? throw new LedgerRuleException("Pick one of the listed kinds.");
        paper.KindId = kind.Id;
        paper.IdentifyStage = PaperStageState.Done;
        var model = Papers.DeserializeModel(paper.MaskedModelJson)
            ?? throw new LedgerRuleException("That paper could not be read.");
        var table = model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var fingerprint = table is null
            ? PapersFingerprint.ComputeHeaderless(paper.Format, 0)
            : PapersFingerprint.Compute(paper.Format, table);
        var template = await templates.FindByFingerprintAsync(kind.Id, paper.Format, fingerprint, ct);
        if (template is { LayoutConfirmed: true })
        {
            paper.TemplateId = template.Id;
            paper.LayoutStage = PaperStageState.Done;
            paper.ReadyStage = PaperStageState.NeedsYou;
        }
        else
        {
            paper.LayoutStage = PaperStageState.NeedsYou;
        }
        await papers.SaveChangesAsync(ct);
        return paper;
    }
}

public sealed record SaveTemplateRequest(Guid? TemplateId, string? Name, IReadOnlyDictionary<string, FieldMapEntry?>? FieldMap,
    PaperOptions? Options);

/// <summary>Saves (or picks) a template for the paper and moves it to the check step.</summary>
public sealed class SavePaperTemplate(
    IPaperStore papers, IPaperTemplateStore templates, IEnumerable<IPaperKind> kinds, IPiiMasker masker)
{
    public async Task<PaperRecord> HandleAsync(Guid id, SaveTemplateRequest request, CancellationToken ct = default)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        var kind = kinds.FirstOrDefault(k => k.Id == paper.KindId && k.Enabled)
            ?? throw new LedgerRuleException("Confirm what the paper is first.");
        var model = Papers.DeserializeModel(paper.MaskedModelJson)
            ?? throw new LedgerRuleException("That paper could not be read.");
        var table = model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()
            ?? throw new LedgerRuleException("No table was found on this paper.");

        PaperTemplate template;
        if (request.TemplateId is { } tid)
        {
            template = await templates.FindAsync(tid, ct)
                ?? throw new LedgerRuleException("That template is not saved.");
            if (template.KindId != kind.Id) throw new LedgerRuleException("That template is for another kind of paper.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.Name))
                throw new LedgerRuleException("Give the template your own name.");
            var map = request.FieldMap ?? new Dictionary<string, FieldMapEntry?>();
            TemplateFieldMap.Check(kind, map, table.Headers);
            // BG-245: an option set whose amount layout resolves to nothing is refused here,
            // before it is stored, instead of silently reading Signed at every later parse.
            var options = request.Options ?? PaperOptions.Default;
            options.EnsureSupported();
            template = new PaperTemplate
            {
                Name = masker.Mask(request.Name.Trim()),
                KindId = kind.Id,
                Format = paper.Format,
                LayoutFingerprint = PapersFingerprint.Compute(paper.Format, table),
                FieldMapJson = FieldMapEntry.ToJson(map),
                OptionsJson = options.ToJson(),
                LayoutConfirmed = true
            };
            await templates.AddAsync(template, ct);
        }

        paper.TemplateId = template.Id;
        paper.LayoutStage = PaperStageState.Done;
        paper.ReadyStage = PaperStageState.NeedsYou;
        // BG-182: saving a fresh layout must not wipe the duplicate flag — a duplicate paper
        // keeps its flag (IsDuplicate) and its inbox word either way.
        paper.Status = paper.IsDuplicate ? "Duplicate" : "Needs you";
        await papers.SaveChangesAsync(ct);
        await templates.SaveChangesAsync(ct);
        return paper;
    }
}

public sealed class GetPaperReview(IPaperStore papers, IPaperTemplateStore templates, IEnumerable<IPaperKind> kinds,
    IImportStore imports, IExpenseStore expenses, IMileageLogStore mileage, ILedgerStore ledger,
    IEnumerable<IPaperKindDestination> destinations)
{
    /// <summary>
    /// BG-186: the screen passes the bank account it has picked, so this route runs the same checks
    /// Add runs and hands back Add's own refusal sentence instead of letting a doomed paper look Ready.
    /// Rows the person left out are not checked; Add never writes them.
    /// </summary>
    public async Task<PaperReviewDto> HandleAsync(Guid id, Guid? bankAccountId = null, CancellationToken ct = default,
        IReadOnlyCollection<int>? leftOut = null)
    {
        var (paper, kind, template, records, notRead) = await LoadAsync(id, ct);
        var existing = await AllStagedRowsAsync(imports, ct);
        var existingExpenses = await expenses.ListAsync(ct);
        var existingTrips = await mileage.ListAsync(ct);
        // With an account picked, the balance is judged the way Add will judge it: a bank balance
        // must move with the signs, not "either way round".
        var judged = template;
        var saved = PaperOptions.Parse(template.OptionsJson);
        if (bankAccountId is { } accountId && saved.Meaning == BalanceMeaning.FromAccountType
            && await imports.FindAccountTypeAsync(accountId, ct) is { } accountType)
            judged = new PaperTemplate
            {
                Name = template.Name, KindId = template.KindId, Format = template.Format,
                LayoutFingerprint = template.LayoutFingerprint, FieldMapJson = template.FieldMapJson,
                OptionsJson = (saved with { BalanceMeaning = RunningBalance.Resolve(saved.Meaning, accountType).ToString() }).ToJson()
            };
        var checks = kind.Check(Papers.DeserializeModel(paper.MaskedModelJson)!, judged,
            leftOut is { Count: > 0 } ? records.Where((_, i) => !leftOut.Contains(i)).ToList() : records, existing,
            existingExpenses, existingTrips);
        // Rows already on file are marked per row and excluded from the Add count; Add skips them.
        var notes = kind.DuplicateNotes(template, records, existingExpenses, existingTrips);
        var addCount = records.Count - notes.Count(n => n is not null);
        // BG-186: the same validator Add runs, so the sentence on the screen is the sentence Add gives.
        // BG-219: a paper marked added whose rows are gone is recoverable — Add stages them
        // again, running every check but the already-added one — so the screen shows exactly
        // what that recovering Add would say, never the dead-end sentence and never silence
        // over a real refusal (a duplicate still refuses here, as it does at Add).
        string? refusal;
        if (paper.ReadyStage == PaperStageState.Done && await ledger.FindLockedThroughAsync(ct) is null)
        {
            var destination = destinations.FirstOrDefault(d => d.KindId == kind.Id);
            refusal = destination is not null && await destination.AlreadyDeliveredAsync(paper, ct) is null
                ? PaperAddChecks.RefusalForRecovery(paper, kind, records, bankAccountId, null)
                : await PaperAddChecks.RefusalAsync(ledger, paper, kind, records, bankAccountId, null, ct);
        }
        else
        {
            refusal = await PaperAddChecks.RefusalAsync(ledger, paper, kind, records, bankAccountId, null, ct);
        }
        return new PaperReviewDto(
            template.Name,
            template.TimesUsed > 0,
            records,
            checks,
            addCount,
            kind.DestinationLabel,
            kind.AddLabel(addCount),
            notes,
            refusal,
            notRead, TemplateId: template.Id, MappedColumns: MappedColumns(paper, template));
    }

    internal async Task<(PaperRecord Paper, IPaperKind Kind, PaperTemplate Template, IReadOnlyList<KindRecord> Records,
        IReadOnlyList<NotReadLine> NotRead)> LoadAsync(Guid id, CancellationToken ct)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        var kind = kinds.FirstOrDefault(k => k.Id == paper.KindId && k.Enabled)
            ?? throw new LedgerRuleException("Confirm what the paper is first.");
        if (paper.TemplateId is null) throw new LedgerRuleException("Match the layout first.");
        var template = await templates.FindAsync(paper.TemplateId.Value, ct)
            ?? throw new LedgerRuleException("That template is not saved.");
        var model = Papers.DeserializeModel(paper.MaskedModelJson)
            ?? throw new LedgerRuleException("That paper could not be read.");
        return (paper, kind, template, kind.BuildRecords(model, template), kind.NotRead(model, template));
    }

    /// <summary>BG-241: "field: file heading" for each mapped field, so a template match can be checked by eye.</summary>
    private static IReadOnlyList<string> MappedColumns(PaperRecord paper, PaperTemplate template)
    {
        var headers = Papers.DeserializeModel(paper.MaskedModelJson)?.Tables
            .OrderByDescending(t => t.Rows.Count).FirstOrDefault()?.Headers;
        var columns = new List<string>();
        foreach (var (field, entry) in FieldMapEntry.ParseFieldMap(template.FieldMapJson))
        {
            if (entry is null) continue;
            var column = headers is null ? null : entry.ResolveColumn(headers);
            columns.Add($"{field}: {(column is { } c ? headers![c] : entry.Header ?? "fixed position")}");
        }
        return columns;
    }

    internal static async Task<IReadOnlyList<StagedRow>> AllStagedRowsAsync(IImportStore imports, CancellationToken ct)
    {
        var rows = new List<StagedRow>();
        foreach (var batch in await imports.GetBatchesAsync(ct))
            rows.AddRange(await imports.GetRowsAsync(batch.Id, ct));
        return rows;
    }
}

public sealed record AddPaperRequest(Guid? BankAccountId, IReadOnlyDictionary<int, string>? PurposeOverrides = null,
    IReadOnlyList<int>? LeftOutRows = null);

public sealed record AddPaperResult(string Destination, Guid BatchId, int Added);

/// <summary>Hands confirmed records to the kind's destination. For statements that is an import batch.</summary>
public sealed class AddPaper(
    IPaperStore papers, IPaperTemplateStore templates, IEnumerable<IPaperKind> kinds, IImportStore imports,
    IEnumerable<IPaperKindDestination> destinations, IPiiMasker masker, IClock clock,
    IExpenseStore expenses, IMileageLogStore mileage, ILedgerStore ledger)
{
    // BG-219: two Adds on the same paper fired back to back (a double submit) both read the
    // paper before either commits, both pass the already-added check, and both stage the rows.
    // The offline app is one process, so a gate per paper serializes them: the second Add runs
    // after the first has saved and becomes the no-op below.
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> PaperGates = new();

    public async Task<AddPaperResult> HandleAsync(Guid id, AddPaperRequest request, CancellationToken ct = default)
    {
        var gate = PaperGates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            return await AddAsync(id, request, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<AddPaperResult> AddAsync(Guid id, AddPaperRequest request, CancellationToken ct)
    {
        var review = new GetPaperReview(papers, templates, kinds, imports, expenses, mileage, ledger, destinations);
        var (paper, kind, template, records, _) = await review.LoadAsync(id, ct);

        // BG-226: refuse only when a record's own year is locked, not when any year is locked.
        // Posting into an earlier, unlocked year is allowed (the year warning asked). A record
        // whose year is locked is refused in a plain sentence before anything stages.
        if (await PaperAddChecks.LockedYearInRecordsAsync(ledger, records, ct) is { } lockedYear)
            throw new LedgerRuleException($"The books are locked through {lockedYear}-12-31. Unlock the books first, or leave the {lockedYear} rows out.");

        var destination = destinations.FirstOrDefault(d => d.KindId == kind.Id)
            ?? throw new LedgerRuleException("This kind of paper has no destination yet.");

        // BG-219: a paper already added is never a dead end. When its rows are on file the
        // second Add is a no-op that answers where they live; when they are nowhere (a
        // discarded batch, or a crash between the two old saves) the Add falls through and
        // stages them again, so stranded rows can always be recovered. Recovery still runs
        // every other check: a duplicate is refused and the kind's own check holds.
        if (paper.ReadyStage == PaperStageState.Done)
        {
            if (await destination.AlreadyDeliveredAsync(paper, ct) is { } done)
                return done;
            if (PaperAddChecks.RefusalForRecovery(paper, kind, records, request.BankAccountId, request.LeftOutRows)
                is { } refusal)
                throw new LedgerRuleException(refusal);
        }
        else if (PaperAddChecks.Refusal(paper, kind, records, request.BankAccountId, request.LeftOutRows) is { } refusal)
        {
            // BG-186: every check Add runs lives in one validator, which the check screen runs too,
            // so a paper that will fail here never looked Ready there.
            throw new LedgerRuleException(refusal);
        }

        // Fixes typed on the check screen, for example a missing business purpose on one trip.
        if (request.PurposeOverrides is { Count: > 0 })
        {
            var fixedRecords = records.ToList();
            foreach (var (index, purpose) in request.PurposeOverrides)
            {
                if (index < 0 || index >= fixedRecords.Count) continue;
                var values = new Dictionary<string, string>(fixedRecords[index].Values)
                {
                    ["purpose"] = masker.Mask(purpose)
                };
                fixedRecords[index] = new KindRecord(values);
            }
            records = fixedRecords;
        }

        // Rows already on file are skipped, and rows the person left out on the check screen are skipped too.
        var skipRows = new HashSet<int>();
        var notes = kind.DuplicateNotes(template, records, await expenses.ListAsync(ct), await mileage.ListAsync(ct));
        for (var i = 0; i < notes.Count; i++)
            if (notes[i] is not null) skipRows.Add(i);
        if (request.LeftOutRows is not null)
            foreach (var row in request.LeftOutRows)
                if (row >= 0 && row < records.Count) skipRows.Add(row);

        // BG-219: marked added before the rows stage, and saved by the same save the rows
        // travel in (every store here shares the one scoped context), so a paper can never
        // be marked added without its rows: one commit carries both, or neither does.
        template.TimesUsed++;
        template.LastUsedUtc = clock.UtcNow;
        paper.ReadyStage = PaperStageState.Done;
        paper.Status = "Ready";

        var result = await destination.DeliverAsync(kind, paper, template, records, request.BankAccountId, skipRows, ct);
        await papers.SaveChangesAsync(ct);
        await templates.SaveChangesAsync(ct);
        return result;
    }
}

/// <summary>Where a kind's confirmed records go. Statements go to the import batch.</summary>
public interface IPaperKindDestination
{
    /// <summary>The kind this destination delivers; the pipeline picks the one that matches the confirmed kind.</summary>
    string KindId { get; }

    /// <summary>Delivers confirmed records. <paramref name="skipRows"/> are row indexes Add skips (already on file, or left out on the check screen); indexes stay stable because the records are not filtered.</summary>
    Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, IReadOnlyCollection<int>? skipRows = null,
        CancellationToken ct = default);

    /// <summary>
    /// BG-219: where this paper's rows already live, or null when none are on file. A second
    /// Add on a paper already added is a no-op that returns this, never a dead end; null is
    /// the recovery signal that lets Add stage the rows again.
    /// </summary>
    Task<AddPaperResult?> AlreadyDeliveredAsync(PaperRecord paper, CancellationToken ct = default);
}
