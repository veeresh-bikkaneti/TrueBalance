using System.Text;
using Application.Interfaces;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Papers.Kinds;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Papers;

/// <summary>End-to-end paper pipeline tests with in-memory fakes. Fixtures are fake; no real papers.</summary>
public class PaperPipelineTests
{
    private const string FakeStatementCsv = """
        Statement Period 01/01/2026 - 01/31/2026
        Opening Balance 1000.00
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop 123 Main Street,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        01/10/2026,Payroll acct 111-222-333,-500.00,695.50
        Closing Balance 695.50
        """;

    private const string FakeTripLogCsv = """
        Date,Destination,Purpose,Miles
        01/03/2026,Client office,Meeting,12.5
        01/07/2026,Airport,Site visit,34.0
        """;

    private const string BrokenStatementCsv = """
        Statement Period 01/01/2026 - 01/31/2026
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,9999.99
        """;

    private static PaperDocument StatementDocument(string csv)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var tableStart = lines.FindIndex(l => l.StartsWith("Date,"));
        var headerLines = lines.Take(tableStart).Select((l, i) => new PaperLine(l, 1, i + 1)).ToList();
        var headers = lines[tableStart].Split(',').ToList();
        var rows = lines.Skip(tableStart + 1)
            .Where(l => l.StartsWith("0") || l.StartsWith("1"))
            .Select((l, i) => (IReadOnlyList<PaperCell>)l.Split(',')
                .Select((c, cIndex) => new PaperCell(c, 1, tableStart + 2 + i, cIndex)).ToList())
            .ToList();
        return new PaperDocument(PaperFormat.Csv, headerLines,
            new List<PaperTable> { new(headers, rows, 1) }, new List<string>());
    }

    private sealed class FakeReader : IPaperReader
    {
        private readonly Func<string, PaperDocument> _parse;
        public FakeReader(string extension, Func<string, PaperDocument> parse) { Extension = extension; _parse = parse; }
        public string Extension { get; }
        public bool SupportsExtension(string extension) => extension == Extension;
        public async Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken ct = default)
        {
            using var reader = new StreamReader(content, Encoding.UTF8, leaveOpen: true);
            return _parse(await reader.ReadToEndAsync(ct));
        }
    }

    private sealed class FakeVault : IDocumentVault
    {
        private readonly Dictionary<Guid, (byte[] Bytes, string Extension)> _docs = new();
        public bool IsUnlocked => true;
        public Task<StoredUpload> SaveAsync(Stream content, long length, string originalFileName, string? contentType,
            CancellationToken ct = default)
        {
            using var ms = new MemoryStream();
            content.CopyTo(ms);
            var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
            var id = Guid.NewGuid();
            _docs[id] = (ms.ToArray(), ext);
            return Task.FromResult(new StoredUpload(id, id.ToString("N") + ext, originalFileName, ext, length, "vault"));
        }
        public Task<Stream?> OpenReadAsync(Guid documentId, string extension, CancellationToken ct = default)
            => Task.FromResult<Stream?>(_docs.TryGetValue(documentId, out var d)
                ? new MemoryStream(d.Bytes) : null);
    }

    private sealed class FakePaperStore : IPaperStore
    {
        public readonly Dictionary<Guid, PaperRecord> Records = new();
        public Task AddAsync(PaperRecord paper, CancellationToken ct = default) { Records[paper.Id] = paper; return Task.CompletedTask; }
        public Task<PaperRecord?> FindAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(Records.GetValueOrDefault(id));
        public Task<IReadOnlyList<PaperRecord>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PaperRecord>>(Records.Values.ToList());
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

    internal sealed class FakeImportStore : IImportStore
    {
        public readonly List<ImportBatch> Batches = new();
        public readonly List<StagedRow> Rows = new();
        public readonly Guid BankAccount = Guid.NewGuid();
        public Task AddBatchAsync(ImportBatch batch, CancellationToken ct = default) { Batches.Add(batch); return Task.CompletedTask; }
        public Task<ImportBatch?> FindBatchAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(Batches.FirstOrDefault(b => b.Id == id));
        public Task<IReadOnlyList<ImportBatch>> GetBatchesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<ImportBatch>>(Batches.ToList());
        public Task AddRowsAsync(IEnumerable<StagedRow> rows, CancellationToken ct = default) { Rows.AddRange(rows); return Task.CompletedTask; }
        public Task<StagedRow?> FindRowAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(Rows.FirstOrDefault(r => r.Id == id));
        public Task<IReadOnlyList<StagedRow>> GetRowsAsync(Guid batchId, CancellationToken ct = default, bool includeDiscarded = false)
            => Task.FromResult<IReadOnlyList<StagedRow>>(Rows.Where(r => r.BatchId == batchId).ToList());
        public Task<IReadOnlyList<StagedRow>> GetAccountRowsAsync(Guid bankAccountId, DateOnly from, DateOnly to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<StagedRow>>(Rows.Where(r => r.BankAccountId == bankAccountId).ToList());
        public Task<Guid?> LastPostedCategoryAsync(string matchKey, CancellationToken ct = default) => Task.FromResult<Guid?>(null);
        public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken ct = default)
            => Task.FromResult(accountId == BankAccount);
        public Task<AccountType?> FindAccountTypeAsync(Guid accountId, CancellationToken ct = default)
            => Task.FromResult<AccountType?>(accountId == BankAccount ? AccountType.Asset : null);
        public Task<CsvMappingProfile?> FindProfileAsync(string bankName, Domain.Enums.PaperFormat format = Domain.Enums.PaperFormat.Csv, CancellationToken ct = default) => Task.FromResult<CsvMappingProfile?>(null);
        public Task AddProfileAsync(CsvMappingProfile profile, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private static (IngestPapers Ingest, FakePaperStore Papers, FakeTemplateStore Templates, FakeImportStore Imports,
        StatementKind Kind, IPiiMasker Masker) Build(PaperDocument document)
    {
        var masker = new MaskingPiiMasker();
        var vault = new FakeVault();
        var papers = new FakePaperStore();
        var templates = new FakeTemplateStore();
        var imports = new FakeImportStore();
        var reader = new FakeReader(".csv", _ => document);
        var kind = new StatementKind();
        return (new IngestPapers(vault, new[] { reader }, masker, papers, new FakeClock(), imports), papers, templates,
            imports, kind, masker);
    }

    private static PaperTemplate StatementTemplate(PaperDocument document, string name = "My bank")
    {
        var table = document.Tables[0];
        var map = new Dictionary<string, FieldMapEntry?>
        {
            ["date"] = new FieldMapEntry(0),
            ["description"] = new FieldMapEntry(1),
            ["amount"] = new FieldMapEntry(2),
            ["balance"] = new FieldMapEntry(3)
        };
        return new PaperTemplate
        {
            Name = name,
            KindId = StatementKind.KindId,
            Format = document.Format,
            LayoutFingerprint = PapersFingerprint.Compute(document.Format, table.Headers),
            FieldMapJson = FieldMapEntry.ToJson(map),
            OptionsJson = new PaperOptions(null, "Signed", false, null, null, "Available").ToJson(),
            LayoutConfirmed = true
        };
    }

    [Fact]
    public void Statement_detector_scores_a_fake_statement_at_80_or_more_and_a_fake_trip_log_under_40()
    {
        var kind = new StatementKind();
        var statement = kind.Score(StatementDocument(FakeStatementCsv));
        var tripLog = kind.Score(StatementDocument(FakeTripLogCsv));
        Assert.True(statement.Score >= 80, $"statement score was {statement.Score}");
        Assert.True(tripLog.Score < 40, $"trip log score was {tripLog.Score}");
        // Evidence strings hold no value from the paper.
        foreach (var e in statement.Evidence)
        {
            Assert.DoesNotContain("4.50", e);
            Assert.DoesNotContain("Coffee", e);
            Assert.DoesNotContain("111-222-333", e);
        }
    }

    [Fact]
    public void Fingerprint_is_the_same_for_same_headers_and_different_values_and_different_when_a_column_is_added()
    {
        var a = StatementDocument(FakeStatementCsv);
        var b = StatementDocument(FakeStatementCsv.Replace("-4.50", "-9.99").Replace("Coffee shop", "Other shop"));
        var withExtra = StatementDocument(FakeStatementCsv.Replace("Date,Description,Amount,Balance",
            "Date,Description,Amount,Balance,Note"));
        Assert.Equal(PapersFingerprint.Compute(a.Format, a.Tables[0].Headers),
            PapersFingerprint.Compute(b.Format, b.Tables[0].Headers));
        Assert.NotEqual(PapersFingerprint.Compute(a.Format, a.Tables[0].Headers),
            PapersFingerprint.Compute(withExtra.Format, withExtra.Tables[0].Headers));
    }

    [Fact]
    public async Task Ingest_masks_the_model_before_saving_and_the_preview_holds_no_fixture_pii()
    {
        var csv = FakeStatementCsv.Replace("Client payment", "42 Oak Avenue 555-123-4567 jane@example.com")
            .Replace("acct 111-222-333", "SSN 123-45-6789 account 9876543210");
        var (ingest, papers, _, _, _, _) = Build(StatementDocument(csv));
        var bytes = Encoding.UTF8.GetBytes(csv);
        var ids = await ingest.HandleAsync(new[]
        {
            new PaperUpload(new MemoryStream(bytes), bytes.Length, "statement.csv", "text/csv")
        });
        var paper = papers.Records[ids[0]];
        Assert.Equal(PaperStageState.Done, paper.ReadStage);
        Assert.Equal(PaperStageState.Done, paper.MaskStage);
        Assert.Equal(PaperStageState.NeedsYou, paper.IdentifyStage);
        var json = paper.MaskedModelJson!;
        foreach (var secret in new[] { "123-45-6789", "9876543210", "42 Oak Avenue", "555-123-4567", "jane@example.com" })
            Assert.DoesNotContain(secret, json);
    }

    [Fact]
    public async Task A_saved_template_is_matched_on_the_next_paper_and_skips_the_layout_step()
    {
        var (ingest, papers, templates, _, kind, _) = Build(StatementDocument(FakeStatementCsv));
        var bytes = Encoding.UTF8.GetBytes(FakeStatementCsv);
        var upload = new PaperUpload(new MemoryStream(bytes), bytes.Length, "statement.csv", "text/csv");
        var ids = await ingest.HandleAsync(new[] { upload });
        templates.Templates.Add(StatementTemplate(StatementDocument(FakeStatementCsv)));
        var setKind = new SetPaperKind(papers, templates, new IPaperKind[] { kind }, new MaskingPiiMasker(), new FakeVault(), new FakeImportStore(), new TrueBalance.Tests.Fakes.FakeExpenseStore());
        var paper = await setKind.HandleAsync(ids[0], StatementKind.KindId);
        Assert.Equal(PaperStageState.Done, paper.IdentifyStage);
        Assert.Equal(PaperStageState.Done, paper.LayoutStage);
        Assert.Equal(templates.Templates[0].Id, paper.TemplateId);
        Assert.Equal(PaperStageState.NeedsYou, paper.ReadyStage);
    }

    [Fact]
    public async Task Balance_check_passes_on_a_statement_that_adds_up_and_warns_on_one_that_does_not()
    {
        var kind = new StatementKind();
        var good = StatementDocument(FakeStatementCsv);
        var bad = StatementDocument(BrokenStatementCsv);
        var template = StatementTemplate(good);
        var goodRecords = kind.BuildRecords(good, template);
        var badRecords = kind.BuildRecords(bad, template);
        var goodChecks = kind.Check(good, template, goodRecords, Array.Empty<StagedRow>(), account: AccountType.Asset);
        var badChecks = kind.Check(bad, template, badRecords, Array.Empty<StagedRow>(), account: AccountType.Asset);
        Assert.Equal(PaperCheckStatus.NotChecked, kind.Check(good, template, goodRecords, Array.Empty<StagedRow>())[0].Status);
        Assert.Equal(PaperCheckStatus.Passed, goodChecks[0].Status);
        Assert.Equal(PaperCheckStatus.Warning, badChecks[0].Status);
    }

    [Fact]
    public async Task Add_creates_one_import_batch_with_the_right_row_count_and_flags_a_duplicate_not_drops_it()
    {
        var document = StatementDocument(FakeStatementCsv);
        var (ingest, papers, templates, imports, kind, masker) = Build(document);
        var bytes = Encoding.UTF8.GetBytes(FakeStatementCsv);
        var ids = await ingest.HandleAsync(new[]
        {
            new PaperUpload(new MemoryStream(bytes), bytes.Length, "statement.csv", "text/csv")
        });
        var template = StatementTemplate(document);
        templates.Templates.Add(template);
        var setKind = new SetPaperKind(papers, templates, new IPaperKind[] { kind }, masker, new FakeVault(), new FakeImportStore(), new TrueBalance.Tests.Fakes.FakeExpenseStore());
        await setKind.HandleAsync(ids[0], StatementKind.KindId);

        // One line is already in the books (matched on the masked text the pipeline stored).
        var existingBatch = ImportBatch.Queue(Guid.NewGuid(), ".csv", DateTime.UtcNow);
        await imports.AddBatchAsync(existingBatch);
        var storedModel = Application.Papers.Papers.DeserializeModel(papers.Records[ids[0]].MaskedModelJson)!;
        var first = StatementKind.Parse(kind.BuildRecords(storedModel, template)[0], PaperOptions.Parse(template.OptionsJson));
        await imports.AddRowsAsync(new[]
        {
            StagedRow.Stage(existingBatch, imports.BankAccount, 1, first.Date, first.Description, first.Amount,
                first.Balance, false)
        });

        var add = new AddPaper(papers, templates, new IPaperKind[] { kind }, imports,
            new IPaperKindDestination[] { new StatementImportDestination(imports) }, masker, new FakeClock(),
            new FakeExpenseStore(), new FakeMileageLogStore(), new InMemoryLedgerStore(), new FakeVault());
        var result = await add.HandleAsync(ids[0], new AddPaperRequest(imports.BankAccount));
        Assert.Equal("import", result.Destination);
        Assert.Equal(3, result.Added);
        var batch = imports.Batches.Single(b => b.Id == result.BatchId);
        Assert.Equal(ImportBatchStatus.Staged, batch.Status);
        Assert.Equal(3, imports.Rows.Count(r => r.BatchId == batch.Id));
        Assert.Single(imports.Rows.Where(r => r.BatchId == batch.Id && r.Status == StagedRowStatus.Duplicate));
    }
}
