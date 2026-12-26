using System.Text;
using System.Text.Json;

using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Papers.Kinds;
using Infrastructure.Papers.Readers;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// A detected header row can hold PII (a name, an email, a street, a phone),
/// so MaskModel must mask Headers exactly like lines and cells before anything
/// is stored or returned by the preview. Fake fixture values only; no real paper.
/// </summary>
public class PaperHeaderMaskingTests
{
    private const string FakeName = "Jane Doe";

    // The masker has no person-name detector; these are the values it must mask.
    private static readonly string[] Secrets = [FakePii.Email, FakePii.StreetAddress, FakePii.Phone];

    private const string FakeCsv = """
        Jane Doe,jane.doe@example.com,742 Example Street,402-555-0182
        2026-01-02,Coffee,-4.50,995.50
        2026-01-03,Pay,1200.00,2195.50
        """;

    private const string FakeHtml = """
        <html><body><table>
        <tr><th>Jane Doe </th><th>jane.doe@example.com </th><th>742 Example Street </th><th>402-555-0182</th></tr>
        <tr><td>2026-01-02 </td><td>Coffee </td><td>-4.50 </td><td>995.50</td></tr>
        <tr><td>2026-01-03 </td><td>Pay </td><td>1200.00 </td><td>2195.50</td></tr>
        </table></body></html>
        """;

    private static string FakeTxt()
    {
        // Fixed-width columns (two-space gaps) so the reader guesses one table
        // whose first row is detected as the header.
        string Row(params string[] cells)
            => string.Join("  ", cells.Select((c, i) => i == cells.Length - 1 ? c : c.PadRight(18)));
        return string.Join('\n',
            Row("Name", "Email", "Address", "Phone"),
            Row(FakeName, FakePii.Email, FakePii.StreetAddress, FakePii.Phone),
            Row("Coffee", "shop", "Main St", "note"),
            Row("Pay", "client", "Elm Ave", "note"),
            Row("Rent", "landlord", "Oak Rd", "note"),
            Row("Tax", "prep", "Pine St", "note"));
    }

    [Theory]
    [InlineData(".csv")]
    [InlineData(".txt")]
    [InlineData(".html")]
    public async Task Header_pii_is_masked_before_saving_and_in_the_preview(string extension)
    {
        IPaperReader reader = extension switch
        {
            ".csv" => new CsvPaperReader(),
            ".txt" => new TxtPaperReader(),
            _ => new HtmlPaperReader(),
        };
        var content = extension switch
        {
            ".csv" => FakeCsv,
            ".txt" => FakeTxt(),
            _ => FakeHtml,
        };
        var bytes = Encoding.UTF8.GetBytes(content);
        var masker = new MaskingPiiMasker();
        var papers = new MemoryPaperStore();
        var ingest = new IngestPapers(new MemoryVault(), new IPaperReader[] { reader }, masker, papers, new FakeClock(),
            new PaperPipelineTests.FakeImportStore());

        var ids = await ingest.HandleAsync(
            [new PaperUpload(new MemoryStream(bytes), bytes.Length, "paper" + extension, "text/plain")]);

        var paper = papers.Records[ids[0]];
        Assert.Equal(PaperStageState.Done, paper.ReadStage);
        Assert.Equal(PaperStageState.Done, paper.MaskStage);

        var preview = new GetPaperPreview(papers, new IPaperKind[] { new StatementKind() });
        var dto = await preview.HandleAsync(paper.Id, 10);
        var previewJson = JsonSerializer.Serialize(dto);

        // The header row was detected (four columns) and is returned, but masked.
        var headers = dto.Tables.SelectMany(t => t.Headers).ToList();
        Assert.Equal(4, headers.Count);

        foreach (var secret in Secrets)
        {
            Assert.DoesNotContain(secret, paper.MaskedModelJson, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, previewJson, StringComparison.Ordinal);
            Assert.DoesNotContain(headers, h => h.Contains(secret, StringComparison.Ordinal));
        }
    }

    private sealed class MemoryVault : IDocumentVault
    {
        private readonly Dictionary<Guid, byte[]> _docs = new();
        public bool IsUnlocked => true;

        public Task<StoredUpload> SaveAsync(Stream content, long length, string originalFileName, string? contentType,
            CancellationToken ct = default)
        {
            using var ms = new MemoryStream();
            content.CopyTo(ms);
            var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
            var id = Guid.NewGuid();
            _docs[id] = ms.ToArray();
            return Task.FromResult(new StoredUpload(id, id.ToString("N") + ext, originalFileName, ext, length, "vault"));
        }

        public Task<Stream?> OpenReadAsync(Guid documentId, string extension, CancellationToken ct = default)
            => Task.FromResult<Stream?>(_docs.TryGetValue(documentId, out var b) ? new MemoryStream(b) : null);
    }

    private sealed class MemoryPaperStore : IPaperStore
    {
        public readonly Dictionary<Guid, PaperRecord> Records = new();
        public Task AddAsync(PaperRecord paper, CancellationToken ct = default) { Records[paper.Id] = paper; return Task.CompletedTask; }
        public Task<PaperRecord?> FindAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(Records.GetValueOrDefault(id));
        public Task<IReadOnlyList<PaperRecord>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PaperRecord>>(Records.Values.ToList());
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }
}
