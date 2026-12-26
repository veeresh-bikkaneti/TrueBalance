using System.Text;
using Application.Interfaces;
using Application.Ledger;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Infrastructure.Services;
using Infrastructure.Vendors;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-137: the same file dropped twice must be flagged in the inbox before anyone
/// builds a second batch, and the post path must refuse duplicate staged rows.
/// Fixtures are fake; no real papers.
/// </summary>
public class DuplicateInboxTests
{
    private const string CsvA = "Date,Description,Amount\n01/02/2026,Coffee shop,-4.50\n";
    private const string CsvB = "Date,Description,Amount\n01/02/2026,Book store,-9.99\n";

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
            => Task.FromResult<Stream?>(_docs.TryGetValue(documentId, out var d) && d.Extension == extension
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

    private sealed class FakeReader : IPaperReader
    {
        public bool SupportsExtension(string extension) => extension == ".csv";
        public Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken ct = default)
            => Task.FromResult(new PaperDocument(PaperFormat.Csv,
                new List<PaperLine>(), new List<PaperTable>(), new List<string>()));
    }

    private static (IngestPapers Ingest, FakePaperStore Papers) Build()
    {
        var papers = new FakePaperStore();
        return (new IngestPapers(new FakeVault(), new IPaperReader[] { new FakeReader() },
            new MaskingPiiMasker(), papers, new FakeClock(), new PaperPipelineTests.FakeImportStore()), papers);
    }

    private static PaperUpload Upload(string csv, string fileName)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        return new PaperUpload(new MemoryStream(bytes), bytes.Length, fileName, "text/csv");
    }

    [Fact]
    public async Task Uploading_content_that_was_already_added_flags_the_second_paper_and_names_the_first()
    {
        var (ingest, papers) = Build();
        var first = await ingest.HandleAsync(new[] { Upload(CsvA, "statement.csv") });
        papers.Records[first[0]].ReadyStage = PaperStageState.Done;
        var second = await ingest.HandleAsync(new[] { Upload(CsvA, "statement.csv") });

        var original = papers.Records[first[0]];
        var duplicate = papers.Records[second[0]];
        Assert.Equal("Needs you", original.Status);
        Assert.Equal("Duplicate", duplicate.Status);
        Assert.Contains(original.FileName, duplicate.ErrorMessage);
    }

    [Fact]
    public async Task Same_file_name_with_different_content_is_not_flagged()
    {
        var (ingest, papers) = Build();
        var first = await ingest.HandleAsync(new[] { Upload(CsvA, "statement.csv") });
        var second = await ingest.HandleAsync(new[] { Upload(CsvB, "statement.csv") });

        Assert.Equal("Needs you", papers.Records[first[0]].Status);
        Assert.Equal("Needs you", papers.Records[second[0]].Status);
        Assert.Null(papers.Records[second[0]].ErrorMessage);
    }

    [Fact]
    public async Task Two_identical_files_in_one_drop_both_wait_until_one_is_added()
    {
        var (ingest, papers) = Build();
        var ids = await ingest.HandleAsync(new[] { Upload(CsvA, "one.csv"), Upload(CsvA, "two.csv") });

        Assert.Equal("Needs you", papers.Records[ids[0]].Status);
        Assert.Equal("Needs you", papers.Records[ids[1]].Status);
    }

    [Fact]
    public async Task The_post_path_refuses_a_duplicate_staged_row_without_an_explicit_override()
    {
        // Post all posts each ready row through PostStagedRow with no duplicate override,
        // so the use case itself must refuse a row flagged Duplicate.
        using var db = new OfflineCPADbContext(new DbContextOptionsBuilder<OfflineCPADbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
        var bank = LedgerTestData.Checking();
        var category = LedgerTestData.Expense();
        db.AddRange(bank, category, LedgerTestData.YearPeriod());
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", new DateTime(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc));
        batch.MarkStaged();
        var row = StagedRow.Stage(batch, bank.Id, 1, new DateOnly(2026, 12, 28), "Fake row one", 48m, null, false);
        row.FlagDuplicate();
        db.ImportBatches.Add(batch);
        db.StagedRows.Add(row);
        db.SaveChanges();

        var poster = new PostStagedRow(new EfImportStore(db), new EfLedgerStore(db), new EfExpenseStore(db), new SystemClock(),
            new EfVendorPaymentStore(db), new EfVendorStore(db));
        await Assert.ThrowsAsync<LedgerRuleException>(() => poster.HandleAsync(
            new PostStagedRowCommand(row.Id, category.Id, false, false, "local")));
        Assert.Equal(StagedRowStatus.Duplicate, row.Status);
        Assert.Empty(db.JournalEntries);
    }
}
