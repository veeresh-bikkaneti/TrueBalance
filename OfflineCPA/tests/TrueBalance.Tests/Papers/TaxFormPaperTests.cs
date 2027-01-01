using System.Text;
using System.Text.Json;
using Application.Interfaces;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Papers.Kinds.Tax;
using Infrastructure.Options;
using Infrastructure.Papers.Readers;
using Infrastructure.Vault;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Papers.Readers;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// TD-181 and TD-182: tax forms are kept as a masked text copy only. Synthetic fixtures; no real forms.
/// Each test reads the kept file back through the vault, and the positive control proves the same
/// strings are in the unmasked input.
/// </summary>
public class TaxFormPaperTests
{
    private const string EmployerEin = "12-3456789";
    private const string Ssn = "123-45-6789";
    private const string Street = "123 Main Street";

    private static readonly string[] W2Secrets = { Ssn, EmployerEin, "3456789", Street };

    private sealed class FakeVault : IDocumentVault
    {
        public readonly Dictionary<Guid, (byte[] Bytes, string Extension, string Name)> Docs = new();
        public bool IsUnlocked => true;
        public Task<StoredUpload> SaveAsync(Stream content, long length, string originalFileName, string? contentType,
            CancellationToken ct = default)
        {
            using var ms = new MemoryStream();
            content.CopyTo(ms);
            var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
            var id = Guid.NewGuid();
            Docs[id] = (ms.ToArray(), ext, originalFileName);
            return Task.FromResult(new StoredUpload(id, id.ToString("N") + ext, originalFileName, ext, length, "vault"));
        }
        public Task<Stream?> OpenReadAsync(Guid documentId, string extension, CancellationToken ct = default)
            => Task.FromResult<Stream?>(Docs.TryGetValue(documentId, out var d) ? new MemoryStream(d.Bytes) : null);
        public Task DeleteAsync(Guid documentId, CancellationToken ct = default) { Docs.Remove(documentId); return Task.CompletedTask; }
    }

    private sealed class FakePaperStore : IPaperStore
    {
        public readonly Dictionary<Guid, PaperRecord> Records = new();
        public Task AddAsync(PaperRecord paper, CancellationToken ct = default) { Records[paper.Id] = paper; return Task.CompletedTask; }
        public Task<PaperRecord?> FindAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(Records.GetValueOrDefault(id));
        public Task<IReadOnlyList<PaperRecord>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PaperRecord>>(Records.Values.ToList());
        public Task RemoveAsync(Guid id, CancellationToken ct = default) { Records.Remove(id); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeTemplateStore : IPaperTemplateStore
    {
        public readonly List<PaperTemplate> Templates = new();
        public Task<PaperTemplate?> FindAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(Templates.FirstOrDefault(t => t.Id == id));
        public Task<PaperTemplate?> FindByFingerprintAsync(string kindId, PaperFormat format, string fingerprint, CancellationToken ct = default)
            => Task.FromResult(Templates.FirstOrDefault(t => t.KindId == kindId && t.Format == format
                && t.LayoutFingerprint == fingerprint));
        public Task<IReadOnlyList<PaperTemplate>> ListByKindAsync(string kindId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PaperTemplate>>(Templates.Where(t => t.KindId == kindId).ToList());
        public Task AddAsync(PaperTemplate template, CancellationToken ct = default) { Templates.Add(template); return Task.CompletedTask; }
        public Task DeleteAsync(Guid id, CancellationToken ct = default) { Templates.RemoveAll(t => t.Id == id); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed record Rig(IngestPapers Ingest, FakeVault Vault, FakePaperStore Papers, FakeTemplateStore Templates,
        PaperPipelineTests.FakeImportStore Imports, MaskingPiiMasker Masker)
    {
        public IReadOnlyList<IPaperKind> Kinds => new IPaperKind[] { new W2Kind(), new W9Kind() };
    }

    private static Rig NewRig()
    {
        var masker = new MaskingPiiMasker();
        var vault = new FakeVault();
        var papers = new FakePaperStore();
        var templates = new FakeTemplateStore();
        var imports = new PaperPipelineTests.FakeImportStore();
        var kinds = new IPaperKind[] { new W2Kind(), new W9Kind() };
        var ingest = new IngestPapers(vault, new IPaperReader[] { new PdfPaperReader() }, masker, papers,
            new FakeClock(), imports, kinds);
        return new Rig(ingest, vault, papers, templates, imports, masker);
    }

    /// <summary>A synthetic one-page PDF with one line of text per entry, top to bottom.</summary>
    private static byte[] Form(params string[] lines) =>
        FakePdf.WithWords(lines.Select((text, i) => (50.0, 700.0 - i * 30.0, text)).ToArray());

    private static PaperUpload Upload(byte[] bytes, string name) =>
        new(new MemoryStream(bytes), bytes.Length, name, "application/pdf");

    private static async Task<byte[]> ReadKept(FakeVault vault, Guid id, string extension)
    {
        await using var stream = await vault.OpenReadAsync(id, extension)
            ?? throw new InvalidOperationException("The kept file is missing.");
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return ms.ToArray();
    }

    private static SetPaperKind KindPicker(Rig rig) => new(rig.Papers, rig.Templates, rig.Kinds, rig.Masker, rig.Vault, rig.Imports, new FakeExpenseStore());

    /// <summary>Positive control: a normal paper with text is stored as its original and listed in the inbox.</summary>
    [Fact]
    public async Task A_normal_paper_with_text_is_stored_and_listed()
    {
        var rig = NewRig();

        var ids = await rig.Ingest.HandleAsync(new[] { Upload(Form("Office supplies 42.10"), "receipt-synthetic.pdf") });

        Assert.Single(rig.Vault.Docs);
        Assert.Equal(ids[0], rig.Papers.Records[ids[0]].Id);
    }

    /// <summary>
    /// A scanned form has no text. Its sealed original and row are kept only until the person picks W-2 or W-9; that
    /// pick refuses it and removes both, so nothing is left in the vault or the inbox.
    /// </summary>
    [Theory]
    [InlineData("w2", "A scanned W-2 can't be kept")]
    [InlineData("w9", "Vendors screen")]
    public async Task A_scanned_tax_form_is_refused_at_the_kind_pick_and_nothing_is_left(string kindId, string expected)
    {
        var scan = FakePdf.WithWords(Array.Empty<(double, double, string)>());
        var rig = NewRig();
        var ids = await rig.Ingest.HandleAsync(new[] { Upload(scan, "scan-synthetic.pdf") });
        Assert.Single(rig.Vault.Docs);

        var error = await Assert.ThrowsAsync<LedgerRuleException>(() => KindPicker(rig).HandleAsync(ids[0], kindId));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.Empty(rig.Vault.Docs);
        Assert.Empty(rig.Papers.Records);
    }

    /// <summary>A kept no-text receipt uses the file: picking W-2 refuses it, and the original and row survive.</summary>
    [Fact]
    public async Task A_scanned_file_kept_as_a_receipt_is_not_removed_by_a_tax_form_pick()
    {
        var scan = FakePdf.WithWords(Array.Empty<(double, double, string)>());
        var rig = NewRig();
        var expenses = new FakeExpenseStore();
        var ids = await rig.Ingest.HandleAsync(new[] { Upload(scan, "receipt-scan-synthetic.pdf") });
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 3, 1), "Sample Vendor", 10m, "Supplies", PaidWith.NotKnown,
            receiptKept: true, sourcePaperId: null, DateTime.UtcNow);
        expense.AttachReceipt(ids[0]);
        await expenses.AddAsync(expense);
        var pick = new SetPaperKind(rig.Papers, rig.Templates, rig.Kinds, rig.Masker, rig.Vault, rig.Imports, expenses);

        var error = await Assert.ThrowsAsync<LedgerRuleException>(() => pick.HandleAsync(ids[0], "w2"));

        Assert.Contains("already in use", error.Message, StringComparison.Ordinal);
        Assert.Single(rig.Vault.Docs);
        Assert.Single(rig.Papers.Records);
    }

    private static async Task<string> UnmaskedText(byte[] pdf)
    {
        var document = await new PdfPaperReader().ReadAsync(new MemoryStream(pdf), ".pdf");
        return string.Join('\n', document.Lines.Select(l => l.Text));
    }

    [Fact]
    public async Task W2_ingest_keeps_only_a_masked_copy_without_ssn_ein_or_street_address()
    {
        var pdf = Form("Wage and Tax Statement",
            $"Employer identification number (EIN) {EmployerEin}",
            $"Employee's social security number {Ssn}",
            $"Employee's address {Street} Springfield IL 62701",
            "Wages, tips, other compensation 52000.00");
        var rig = NewRig();

        var ids = await rig.Ingest.HandleAsync(new[] { Upload(pdf, "w2-synthetic.pdf") });
        var paper = rig.Papers.Records[ids[0]];

        // Positive control: the same strings are in the unmasked input.
        var unmasked = await UnmaskedText(pdf);
        foreach (var secret in W2Secrets)
            Assert.Contains(secret, unmasked);

        // The kept file, read back through the vault, and every stored field of the paper.
        var keptText = Encoding.UTF8.GetString(await ReadKept(rig.Vault, paper.Id, ".txt"));
        var everything = keptText + JsonSerializer.Serialize(paper) + rig.Vault.Docs[paper.Id].Name;
        foreach (var secret in W2Secrets)
            Assert.DoesNotContain(secret, everything);
        Assert.Contains("Wage and Tax Statement", keptText);
        Assert.Equal(PaperStageState.Done, paper.ReadStage);
        Assert.Equal(PaperStageState.Done, paper.MaskStage);
    }

    [Fact]
    public async Task W9_ingest_keeps_a_masked_copy_and_shows_vendor_last_four_and_date()
    {
        var pdf = Form("Request for Taxpayer Identification Number",
            "Name: Acme Example Supply Co",
            $"Tax ID: {EmployerEin}",
            "Address: 123 Main Street Springfield IL 62701",
            "Date: 03/15/2026");
        var rig = NewRig();
        var ids = await rig.Ingest.HandleAsync(new[] { Upload(pdf, "w9-synthetic.pdf") });
        var paper = rig.Papers.Records[ids[0]];

        var unmasked = await UnmaskedText(pdf);
        Assert.Contains(EmployerEin, unmasked);
        Assert.Contains(Street, unmasked);

        var keptText = Encoding.UTF8.GetString(await ReadKept(rig.Vault, paper.Id, ".txt"));
        var everything = keptText + JsonSerializer.Serialize(paper) + rig.Vault.Docs[paper.Id].Name;
        foreach (var secret in new[] { EmployerEin, "3456789", Street })
            Assert.DoesNotContain(secret, everything);

        // The person confirms the kind, then the check screen shows the three values from the masked model.
        await new SetPaperKind(rig.Papers, rig.Templates, rig.Kinds, rig.Masker, rig.Vault, rig.Imports, new FakeExpenseStore()).HandleAsync(ids[0], "w9");
        var values = new W9Kind().BuildRecords(Application.Papers.Papers.ModelFor(paper)!, rig.Templates.Templates[0])[0].Values;
        var shown = string.Join(", ", values.Select(kv => $"{kv.Key}={kv.Value}"));
        Assert.True(values["vendor"].Contains("Acme Example"), $"values: {shown}");
        Assert.True(values["taxIdLastFour"] == "6789", $"values: {shown}");
        Assert.True(values["date"] == "03/15/2026", $"values: {shown}");
    }

    [Fact]
    public async Task Adding_a_W2_posts_nothing_and_creates_no_ledger_entry_or_staged_row()
    {
        var rig = NewRig();
        var ids = await rig.Ingest.HandleAsync(new[] { Upload(Form("Wage and Tax Statement", $"Employee's address {Street}"), "w2.pdf") });
        await new SetPaperKind(rig.Papers, rig.Templates, rig.Kinds, rig.Masker, rig.Vault, rig.Imports, new FakeExpenseStore()).HandleAsync(ids[0], "w2");
        var ledger = new InMemoryLedgerStore();
        var add = new AddPaper(rig.Papers, rig.Templates, rig.Kinds, rig.Imports, Array.Empty<IPaperKindDestination>(),
            rig.Masker, new FakeClock(), new FakeExpenseStore(), new FakeMileageLogStore(), ledger, rig.Vault);

        var result = await add.HandleAsync(ids[0], new AddPaperRequest(null));

        Assert.Equal("masked copy", result.Destination);
        Assert.Empty(rig.Imports.Batches);
        Assert.Empty(rig.Imports.Rows);
        Assert.Equal(0, ledger.SaveCount);
        Assert.Empty(ledger.AuditRecords);
        Assert.Equal(PaperStageState.Done, rig.Papers.Records[ids[0]].ReadyStage);
    }

    [Fact]
    public async Task Picking_the_W2_kind_for_a_file_that_is_not_a_W2_is_refused()
    {
        var rig = NewRig();
        var ids = await rig.Ingest.HandleAsync(new[]
        {
            Upload(Form("Statement Period 01/01/2026 - 01/31/2026", "01/02/2026 Coffee shop -4.50 995.50"), "statement.pdf")
        });
        var setKind = new SetPaperKind(rig.Papers, rig.Templates, rig.Kinds, rig.Masker, rig.Vault, rig.Imports, new FakeExpenseStore());

        var error = await Assert.ThrowsAsync<LedgerRuleException>(() => setKind.HandleAsync(ids[0], "w2"));

        Assert.Equal("This file doesn't read as a W-2.", error.Message);
        Assert.Null(rig.Papers.Records[ids[0]].KindId);
    }

    [Fact]
    public async Task An_ordinary_statement_keeps_its_original_bytes()
    {
        var pdf = FakePdf.WithWords((50.0, 700.0, "Statement Period 01/01/2026 - 01/31/2026"),
            (50.0, 670.0, "01/02/2026 Coffee shop -4.50 995.50"));
        var rig = NewRig();

        var ids = await rig.Ingest.HandleAsync(new[] { Upload(pdf, "statement.pdf") });
        var paper = rig.Papers.Records[ids[0]];

        Assert.Equal(pdf, await ReadKept(rig.Vault, paper.Id, ".pdf"));
        Assert.Equal(PaperFormat.Pdf, paper.Format);
    }

    [Fact]
    public async Task W9_with_an_SSN_keeps_only_the_last_four_digits()
    {
        var pdf = Form("Request for Taxpayer Identification Number", "Name: Jane Sample", $"SSN: {Ssn}", "Date: 02/01/2026");
        var rig = NewRig();
        var ids = await rig.Ingest.HandleAsync(new[] { Upload(pdf, "w9-ssn.pdf") });
        var paper = rig.Papers.Records[ids[0]];

        Assert.Contains(Ssn, await UnmaskedText(pdf));
        var keptText = Encoding.UTF8.GetString(await ReadKept(rig.Vault, paper.Id, ".txt"));
        var everything = keptText + JsonSerializer.Serialize(paper) + rig.Vault.Docs[paper.Id].Name;
        foreach (var secret in new[] { Ssn, "123-45", "45-6789" })
            Assert.DoesNotContain(secret, everything);

        await new SetPaperKind(rig.Papers, rig.Templates, rig.Kinds, rig.Masker, rig.Vault, rig.Imports, new FakeExpenseStore()).HandleAsync(ids[0], "w9");
        var values = new W9Kind().BuildRecords(Application.Papers.Papers.ModelFor(paper)!, rig.Templates.Templates[0])[0].Values;
        Assert.Contains("Jane Sample", values["vendor"]);
        Assert.Equal("6789", values["taxIdLastFour"]);
        Assert.Equal("02/01/2026", values["date"]);
    }

    [Fact]
    public async Task W2_kept_copy_read_back_through_the_real_encrypted_vault_holds_no_secrets()
    {
        var folder = Directory.CreateTempSubdirectory("tb-w2-vault-").FullName;
        var vault = new EncryptedFileVault(Options.Create(new UploadOptions { Directory = folder }));
        await vault.UnlockAsync("fake passphrase for tests");
        var papers = new FakePaperStore();
        var ingest = new IngestPapers(vault, new IPaperReader[] { new PdfPaperReader() }, new MaskingPiiMasker(), papers,
            new FakeClock(), new PaperPipelineTests.FakeImportStore(), new IPaperKind[] { new W2Kind(), new W9Kind() });
        var pdf = Form("Wage and Tax Statement",
            $"Employer identification number (EIN) {EmployerEin}",
            $"Employee's social security number {Ssn}",
            $"Employee's address {Street} Springfield IL 62701");
        var ids = await ingest.HandleAsync(new[] { Upload(pdf, "w2-vault.pdf") });
        var paper = papers.Records[ids[0]];

        await using var stream = await vault.OpenReadAsync(paper.Id, ".txt")
            ?? throw new InvalidOperationException("The kept file is missing.");
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        var keptText = Encoding.UTF8.GetString(ms.ToArray());
        var everything = keptText + JsonSerializer.Serialize(paper);
        foreach (var secret in W2Secrets)
            Assert.DoesNotContain(secret, everything);
        Assert.Contains("Wage and Tax Statement", keptText);
    }
}
