using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Application.Interfaces;
using Application.Ledger;
using Application.Papers.Headers;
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
    IReadOnlyList<PaperSuggestionDto> Suggestions, string? RowCountNotice = null,
    IReadOnlyList<HeaderChoice>? HeaderLines = null, int HeaderLine = -1);

public sealed record PaperTableDto(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<PaperCell>> Rows);

/// <summary>
/// The check screen's data. <paramref name="Refusal"/> is BG-186: the exact sentence Add would
/// refuse this paper with, or null when Add would go ahead, so a paper that will fail never shows Ready.
/// </summary>
public sealed record PaperReviewDto(
    string TemplateName, bool MatchedTemplate, IReadOnlyList<KindRecord> Records,
    IReadOnlyList<PaperCheck> Checks, int AddCount, string DestinationLabel, string PrimaryLabel,
    IReadOnlyList<string?> RowNotes, string? Refusal = null, IReadOnlyList<NotReadLine>? NotRead = null,
    Guid? TemplateId = null, IReadOnlyList<string>? MappedColumns = null, bool AlreadyAdded = false,
    IReadOnlyList<HandLine>? HandLines = null);

/// <summary>
/// Stores each dropped file in the vault through the existing upload path, then runs
/// Read and Mask. The masked neutral model is all that is ever stored on the record;
/// originals stay sealed in the vault. A file whose content matches a paper that was
/// already added is stored but flagged Duplicate, naming that file, so a second drop of
/// the same paper cannot silently build a second batch.
/// </summary>
public sealed class IngestPapers(
    IDocumentVault vault, IEnumerable<IPaperReader> readers, IPiiMasker masker, IPaperStore papers, IClock clock,
    IImportStore imports, IEnumerable<IPaperKind>? kinds = null)
{
    public async Task<IReadOnlyList<Guid>> HandleAsync(IReadOnlyList<PaperUpload> files, CancellationToken ct = default)
    {
        vault.EnsureUnlocked();
        var ids = new List<Guid>();
        foreach (var file in files)
        {
            await using var content = file.Content;
            // Buffer once: the file is read and masked in memory, and only then is anything sealed in the vault.
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, ct);
            ids.Add((await KeepAsync(file.FileName, file.ContentType, buffer.ToArray(), formsOnly: false, ct))!.Value);
        }

        await papers.SaveChangesAsync(ct);
        return ids;
    }

    /// <summary>
    /// TD-181/TD-182: the upload and watched-folder routes call this before they store a file. When the file reads
    /// as a tax form, it is kept as a masked copy only and its paper id comes back. Otherwise nothing is saved and
    /// null comes back, so the caller stores the file the usual way.
    /// </summary>
    public async Task<Guid?> KeepTaxFormAsync(byte[] bytes, string fileName, string? contentType, CancellationToken ct = default)
    {
        vault.EnsureUnlocked();
        var id = await KeepAsync(fileName, contentType, bytes, formsOnly: true, ct);
        if (id is not null) await papers.SaveChangesAsync(ct);
        return id;
    }

    /// <summary>
    /// Reads and masks one file in memory, then seals the copy the file keeps and records the paper. With
    /// <paramref name="formsOnly"/>, a file that is not a tax form returns null before anything is saved.
    /// </summary>
    private async Task<Guid?> KeepAsync(string fileName, string? contentType, byte[] bytes, bool formsOnly, CancellationToken ct)
    {
        var copies = new PaperCopies(papers, vault, imports);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var reader = readers.FirstOrDefault(r => r.SupportsExtension(extension));

        PaperDocument? raw = null;
        PaperDocument? masked = null;
        string? readError = null;
        if (reader is null || Papers.FormatFromExtension(extension) is null)
        {
            readError = "That file type is not supported yet.";
        }
        else
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                using var replay = new MemoryStream(bytes);
                raw = await reader.ReadAsync(replay, extension, timeout.Token);
                masked = MaskModel(raw, masker);
            }
            catch (PaperReadException ex)
            {
                readError = ex.Message;
            }
            catch (OperationCanceledException)
            {
                readError = "Reading took too long and was stopped.";
            }
        }

        // TD-181/TD-182: a tax form is kept as a masked text copy only. Every other file keeps its original bytes.
        IPaperKind? form = null;
        if (masked is { } present)
            form = (kinds ?? Array.Empty<IPaperKind>()).FirstOrDefault(k => k.KeepsMaskedCopyOnly && k.IsForm(present));
        if (formsOnly && form is null)
            return null;
        // The kept copy: a form may keep less than its masked model (a W-9 keeps name, last four and date).
        var kept = masked is null ? null : form is null ? masked : form.KeptCopy(raw!, masked);
        var saved = form is null ? bytes : System.Text.Encoding.UTF8.GetBytes(RenderMasked(kept!));
        var safeName = masker.Mask(Path.GetFileName(fileName));
        using var sealedCopy = new MemoryStream(saved);
        var stored = await vault.SaveAsync(sealedCopy, saved.Length,
            form is null ? fileName : Path.ChangeExtension(safeName, ".txt"),
            form is null ? contentType : "text/plain", ct);
        var paper = new PaperRecord
        {
            Id = stored.Id,
            FileName = safeName,
            Format = Papers.FormatFromExtension(stored.Extension) ?? PaperFormat.Text,
            CreatedUtc = clock.UtcNow
        };

        // Content that was already added is a double-posting risk: the row is still read
        // and masked like any other, but the inbox flags it and names the added file.
        // The duplicate hash is taken from the bytes actually saved.
        var duplicateOf = await copies.FindAddedAsync(Convert.ToHexString(SHA256.HashData(saved)), except: null, ct);
        if (masked is null)
        {
            paper.ReadStage = PaperStageState.Failed;
            paper.Status = "Can't read";
            paper.ErrorMessage = readError;
            await papers.AddAsync(paper, ct);
            return paper.Id;
        }

        paper.ReadStage = PaperStageState.Done;
        paper.MaskStage = PaperStageState.Done;
        paper.MaskedModelJson = Papers.SerializeModel(kept!);
        paper.IdentifyStage = PaperStageState.NeedsYou;
        paper.Status = "Needs you";
        if (duplicateOf is not null)
            PaperCopies.Flag(paper, duplicateOf);
        await papers.AddAsync(paper, ct);
        return paper.Id;
    }

    /// <summary>The masked text copy a tax form keeps: each masked line, then each masked table row.</summary>
    private static string RenderMasked(PaperDocument masked) => string.Join('\n',
        masked.Lines.Select(l => l.Text)
            .Concat(masked.Tables.SelectMany(t => t.Rows).Select(row => string.Join(" | ", row.Select(c => c.Text)))));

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
        var model = Papers.ModelFor(paper)
            ?? throw new LedgerRuleException("That paper could not be read.");
        var take = Math.Clamp(rows, 1, 100);
        var table = model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var stored = Papers.DeserializeModel(paper.MaskedModelJson)!;
        var suggestions = kinds.Select(k =>
        {
            var s = k.Score(stored);
            return new PaperSuggestionDto(k.Id, k.DisplayName, k.Enabled, s.Score, s.Evidence, k.DestinationLabel,
                k.Fields.Select(f => new PaperFieldDto(f.Name, f.Needed, f.Meaning, f.Type.ToString())).ToList(),
                k.GuessMap(LargestHeaders(LinesAsColumns.View(stored, k.Id))));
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

        var (headerLines, headerLine) = table is null or { FromLines: true } ? ([], -1) : HeaderPick.Choices(table);
        return new PaperPreviewDto(
            model.Lines.Take(take).ToList(),
            model.Tables.Select(t => new PaperTableDto(t.Headers, t.Rows.Take(take).ToList())).ToList(),
            model.Warnings,
            suggestions,
            rowCountNotice, headerLines, headerLine);
    }

    private static IReadOnlyList<string> LargestHeaders(PaperDocument document)
        => document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()?.Headers ?? Array.Empty<string>();
}

/// <summary>The person confirms the kind; a matched confirmed template skips the layout step.</summary>
public sealed class SetPaperKind(IPaperStore papers, IPaperTemplateStore templates, IEnumerable<IPaperKind> kinds,
    IPiiMasker masker, IDocumentVault vault, IImportStore imports, IExpenseStore expenses)
{
    private const string InUse = "This scanned file is already in use, so it was not removed: a kept receipt, a line in Sort and post, "
        + "or a paper already added still needs it. Nothing was changed.";
    private const string NoTextW2 = "A scanned W-2 can't be kept. It has no text to read, so nothing was stored and the file was removed from the inbox.";
    private const string NoTextW9 = "A scanned W-9 can't be kept. It has no text to read, so nothing was stored and the file was removed from the inbox. "
        + "Type the vendor name, the last four digits of the tax ID and the date you received the form on the Vendors screen instead.";

    /// <summary>The links PurgeOriginals counts: a kept expense receipt, and any staged row or batch from the file.</summary>
    private async Task<bool> IsInUseAsync(Guid documentId, CancellationToken ct)
    {
        if ((await expenses.ListAsync(ct)).Any(expense => expense.ReceiptPaperId == documentId)) return true;
        foreach (var batch in await imports.GetBatchesAsync(ct))
        {
            if (batch.DocumentId == documentId) return true;
            if ((await imports.GetRowsAsync(batch.Id, ct, includeDiscarded: true)).Any(row => row.DocumentId == documentId)) return true;
        }

        return false;
    }

    public async Task<PaperRecord> HandleAsync(Guid id, string kindId, CancellationToken ct = default)
    {
        var paper = await papers.FindAsync(id, ct) ?? throw new LedgerRuleException("That paper is not in the inbox.");
        var kind = kinds.FirstOrDefault(k => k.Id == kindId && k.Enabled)
            ?? throw new LedgerRuleException("Pick one of the listed kinds.");
        var model = Papers.ModelFor(paper);
        // TD-181 follow-up: a file with no text cannot be read as a W-2 or W-9, so the refusal removes what was kept
        // for it (the sealed original and the inbox row). Other kinds keep a no-text file, as before.
        if (model is null && kind.KeepsMaskedCopyOnly)
        {
            // Never remove a file something depends on: a kept receipt, a staged line, or a paper already added.
            if (paper.ReadyStage == PaperStageState.Done || paper.Status == "Ready" || await IsInUseAsync(paper.Id, ct))
                throw new LedgerRuleException(InUse);
            await vault.DeleteAsync(paper.Id, ct);
            await papers.RemoveAsync(paper.Id, ct);
            await papers.SaveChangesAsync(ct);
            throw new LedgerRuleException(kind.Id == "w9" ? NoTextW9 : NoTextW2);
        }
        if (model is null) throw new LedgerRuleException("That paper could not be read.");
        // TD-181/TD-182: a tax form kind is picked only for a file that reads as that form.
        if (kind.KeepsMaskedCopyOnly && !kind.IsForm(model))
            throw new LedgerRuleException($"This file doesn't read as a {kind.DisplayName}.");
        // The model depends on the kind (a receipt shows its lines as columns), so build it again once the kind is set.
        paper.KindId = kind.Id;
        paper.IdentifyStage = PaperStageState.Done;
        model = Papers.ModelFor(paper)!;
        if (kind.KeepsMaskedCopyOnly)
        {
            // A form has no table to map, so its one layout is confirmed as soon as the kind is picked.
            var formFingerprint = PapersFingerprint.ComputeHeaderless(paper.Format, 0);
            var layout = await templates.FindByFingerprintAsync(kind.Id, paper.Format, formFingerprint, ct);
            if (layout is null)
            {
                layout = new PaperTemplate
                {
                    Name = kind.DisplayName,
                    KindId = kind.Id,
                    Format = paper.Format,
                    LayoutFingerprint = formFingerprint,
                    FieldMapJson = FieldMapEntry.ToJson(new Dictionary<string, FieldMapEntry?>()),
                    OptionsJson = PaperOptions.Default.ToJson(),
                    LayoutConfirmed = true
                };
                await templates.AddAsync(layout, ct);
                await templates.SaveChangesAsync(ct);
            }
            paper.TemplateId = layout.Id;
            paper.LayoutStage = PaperStageState.Done;
            paper.ReadyStage = PaperStageState.NeedsYou;
            await papers.SaveChangesAsync(ct);
            return paper;
        }
        var table = model.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var fingerprint = table is null
            ? PapersFingerprint.ComputeHeaderless(paper.Format, 0)
            : PapersFingerprint.Compute(paper.Format, table);
        var template = table is not null && LinesAsColumns.HasUnnamedLine(table) ? null
            : await templates.FindByFingerprintAsync(kind.Id, paper.Format, fingerprint, ct);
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
        var model = Papers.ModelFor(paper)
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
    IEnumerable<IPaperKindDestination> destinations, IDocumentVault vault)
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
        await new PaperCopies(papers, vault, imports).ClearStaleFlagAsync(paper, ct);
        var existing = await AllStagedRowsAsync(imports, ct);
        var existingExpenses = await expenses.ListAsync(ct);
        var existingTrips = await mileage.ListAsync(ct);
        // The balances are judged the way Add will judge them, so nothing is judged until an account is picked.
        AccountType? account = bankAccountId is { } accountId ? await imports.FindAccountTypeAsync(accountId, ct) : null;
        var checks = kind.Check(Papers.ModelFor(paper)!, template,
            leftOut is { Count: > 0 } ? records.Where((_, i) => !leftOut.Contains(i)).ToList() : records, existing,
            existingExpenses, existingTrips, account);
        // Rows already on file are marked per row and excluded from the Add count; Add skips them.
        var notes = kind.DuplicateNotes(template, records, existingExpenses, existingTrips);
        var addCount = records.Count - notes.Count(n => n is not null);
        // BG-186: the same validator Add runs, so the sentence on the screen is the sentence Add gives.
        // BG-219: a paper marked added whose rows are gone is recoverable — Add stages them
        // again, running every check but the already-added one — so the screen shows exactly
        // what that recovering Add would say, never the dead-end sentence and never silence
        // over a real refusal (a duplicate still refuses here, as it does at Add).
        string? refusal;
        // The same question Add asks, so the screen and the route can never disagree on "already added".
        var destination = destinations.FirstOrDefault(d => d.KindId == kind.Id);
        var alreadyAdded = paper.ReadyStage == PaperStageState.Done
            && (destination is null || await destination.AlreadyDeliveredAsync(paper, ct) is not null);
        if (paper.ReadyStage == PaperStageState.Done && !alreadyAdded)
        {
            refusal = await PaperAddChecks.LockedYearInRecordsAsync(ledger, records, ct) is { } locked
                ? $"The books are locked through {locked}-12-31. Unlock the books first, or leave the {locked} rows out."
                : PaperAddChecks.RefusalForRecovery(paper, kind, records, bankAccountId, null);
        }
        else
        {
            refusal = await PaperAddChecks.RefusalAsync(ledger, paper, kind, records, bankAccountId, null, ct);
        }
        refusal ??= checks.FirstOrDefault(c => c.BlocksAdd)?.Detail;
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
            notRead, TemplateId: template.Id, MappedColumns: MappedColumns(paper, template), AlreadyAdded: alreadyAdded,
            HandLines: alreadyAdded || paper.KindId != "statement" ? [] : AddSkippedLine.Typed(Papers.ModelFor(paper)!));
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
        var model = Papers.ModelFor(paper)
            ?? throw new LedgerRuleException("That paper could not be read.");
        return (paper, kind, template, kind.BuildRecords(model, template), kind.NotRead(model, template));
    }

    /// <summary>BG-241: "field: file heading" for each mapped field, so a template match can be checked by eye.</summary>
    private static IReadOnlyList<string> MappedColumns(PaperRecord paper, PaperTemplate template)
    {
        var headers = Papers.ModelFor(paper)?.Tables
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
    IExpenseStore expenses, IMileageLogStore mileage, ILedgerStore ledger, IDocumentVault vault)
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
        var review = new GetPaperReview(papers, templates, kinds, imports, expenses, mileage, ledger, destinations, vault);
        var (paper, kind, template, records, _) = await review.LoadAsync(id, ct);
        var copies = new PaperCopies(papers, vault, imports);
        await copies.ClearStaleFlagAsync(paper, ct);

        // BG-226: refuse only when a record's own year is locked, not when any year is locked.
        // Posting into an earlier, unlocked year is allowed (the year warning asked). A record
        // whose year is locked is refused in a plain sentence before anything stages.
        if (await PaperAddChecks.LockedYearInRecordsAsync(ledger, records, ct) is { } lockedYear)
            throw new LedgerRuleException($"The books are locked through {lockedYear}-12-31. Unlock the books first, or leave the {lockedYear} rows out.");

        // TD-181/TD-182: a tax form posts nothing, so it has no destination. Add only marks it added.
        if (kind.KeepsMaskedCopyOnly)
        {
            if (paper.ReadyStage != PaperStageState.Done
                && PaperAddChecks.Refusal(paper, kind, records, request.BankAccountId, request.LeftOutRows) is { } formRefusal)
                throw new LedgerRuleException(formRefusal);
            paper.ReadyStage = PaperStageState.Done;
            paper.Status = "Ready";
            await papers.SaveChangesAsync(ct);
            return new AddPaperResult("masked copy", Guid.Empty, 0);
        }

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
        await copies.FlagWaitingCopiesAsync(paper, ct);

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
