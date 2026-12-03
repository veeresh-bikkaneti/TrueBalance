using System.Text;
using Application.Imports;
using Application.Interfaces;
using Application.Uploads;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Papers.Readers;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Sqlite;

public sealed class EncryptedSqliteImportTests : SqliteStoreTestBase, IDisposable
{
    private const string Bank = "Fake Bank 1";

    // Full statement import of obviously fake data: PII in the description plus
    // a distinctive memo ("xylophone-42") that no PII masker would touch.
    private const string Csv = "date,description,amount,balance\n" +
        $"2026-06-15,Fake Payer {FakePii.SsnFormatted} acct {FakePii.AccountNumberA} {FakePii.Phone} {FakePii.Email} {FakePii.StreetAddress},1234.56,1234.56\n" +
        $"2026-06-16,Fake Vendor memo xylophone-42 card {FakePii.CardNumberSpaced},-4.25,1230.31\n";

    private readonly string _csvPath = Path.Combine(Path.GetTempPath(), $"tb-{Guid.NewGuid():N}.csv");

    void IDisposable.Dispose()
    {
        File.Delete(_csvPath);
        base.Dispose();
    }

    // Contract item 10d: after a full import, the raw database bytes hold none
    // of the imported fake PII, memo text or amounts.
    [Fact]
    public async Task A_full_import_leaves_no_plain_data_in_the_database_file()
    {
        using var provider = Provider();
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            var checking = LedgerTestData.Checking();
            db.AddRange(checking, LedgerTestData.Expense(), LedgerTestData.YearPeriod());
            await db.SaveChangesAsync();

            await File.WriteAllTextAsync(_csvPath, Csv);
            var batchId = await new QueueImport(new EfImportStore(db), new SystemClock())
                .HandleAsync(Guid.NewGuid(), ".csv");
            var staged = await new ImportStatement(new EfImportStore(db), new Vault(_csvPath),
                    new IStatementImporter[] { new ReaderStatementImporter(new CsvPaperReader(), ".csv") }, new MaskingPiiMasker())
                .HandleAsync(new ImportStatementCommand(batchId, checking.Id, Bank,
                    new ConfirmedLayout(AmountLayout.Signed)));

            Assert.True(staged > 0);
            Assert.Equal(2, await db.StagedRows.CountAsync());
        }

        // Pooled connections hold the file open; close them before reading bytes.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var files = Directory.GetFiles(Root, "truebalance.db*");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(file));
            foreach (var raw in FakePii.AllRaw.Append("xylophone-42").Append("1234.56").Append("1230.31"))
            {
                Assert.False(text.Contains(raw, StringComparison.Ordinal),
                    $"{Path.GetFileName(file)} holds '{raw}' in plain text.");
            }
        }
    }
    /// <summary>Reads the staged CSV from the temp file, like the import test doubles do.</summary>
    private sealed class Vault(string path) : IDocumentVault
    {
        public bool IsUnlocked => true;

        public Task<StoredUpload> SaveAsync(Stream content, long length, string originalFileName,
            string? contentType, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Nothing is stored in this test.");

        public Task<Stream?> OpenReadAsync(Guid documentId, string extension,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Stream?>(File.Exists(path)
                ? new MemoryStream(File.ReadAllBytes(path))
                : null);
    }
}
