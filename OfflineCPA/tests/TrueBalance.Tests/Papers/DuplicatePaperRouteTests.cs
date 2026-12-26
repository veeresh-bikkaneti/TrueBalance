using Microsoft.Extensions.DependencyInjection;
using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-182 round 3, through the real HTTP host from fresh seeded books: the same CSV dropped twice
/// flags the second paper Duplicate, and adding it is refused with an "already added on <date>"
/// message — no second batch, no "Post anyway" path.
/// </summary>
public sealed class DuplicatePaperRouteTests : IDisposable
{
    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        01/10/2026,Office supplies,-500.00,695.50
        """;

    private const string StatementQfx = """
        OFXHEADER:100
        DATA:OFXSGML
        <OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKTRANLIST>
        <STMTTRN><TRNTYPE>DEBIT<DTPOSTED>20260102<TRNAMT>-4.50<NAME>COFFEE SHOP
        <STMTTRN><TRNTYPE>CREDIT<DTPOSTED>20260103<TRNAMT>1200.00<MEMO>SALARY
        </BANKTRANLIST></STMTRS></OFX>
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-duplicate-paper", Guid.NewGuid().ToString("N"));

    public DuplicatePaperRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static Task MarkAddedAsync(TestHost host, Guid paperId) => host.WithServicesAsync(async services =>
    {
        var store = services.GetRequiredService<Application.Papers.Ports.IPaperStore>();
        var paper = (await store.FindAsync(paperId))!;
        (paper.ReadyStage, paper.Status) = (Domain.Entities.PaperStageState.Done, "Ready");
        await store.SaveChangesAsync();
        return 0;
    });

    /// <summary>
    /// BG-301: a file that was uploaded but never added blocks nobody. Whichever copy is added first
    /// wins, and only then does the other one become the duplicate.
    /// </summary>
    [Fact]
    public async Task A_copy_of_a_paper_nobody_added_can_be_added_once()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "1000").GetProperty("accountId").GetGuid();
        var first = await host.UploadAsync(StatementCsv, "january.csv");
        var second = await host.UploadAsync(StatementCsv, "january-again.csv");
        Assert.Equal("Needs you", await StatusAsync(second));

        await host.AddStatementAsync(second, bank);

        Assert.Equal("Duplicate", await StatusAsync(first));
        await host.PostAsync($"/api/papers/{first}/kind", new { kindId = "statement" });
        var refused = await host.PostResponseAsync($"/api/papers/{first}/add", new { bankAccountId = bank });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Single((await host.GetAsync("/api/imports")).EnumerateArray());

        async Task<string?> StatusAsync(Guid id) => (await host.GetAsync("/api/papers")).EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == id).GetProperty("status").GetString();
    }

    // Regression: found by blind QA (case E) on 2026-12-26.

    /// <summary>
    /// A discarded import put nothing in the books, so its paper blocks nobody: the waiting copy is freed,
    /// a new upload is no duplicate, and once one of them is added the rest are duplicates again.
    /// </summary>
    [Fact]
    public async Task A_repeat_line_posts_only_with_the_confirm_flag()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().ToList();
        Guid Account(string start) => accounts.First(a => a.GetProperty("code").GetString()!.StartsWith(start, StringComparison.Ordinal))
            .GetProperty("accountId").GetGuid();
        await host.AddStatementAsync(await host.UploadAsync(StatementCsv, "one.csv"), Account("1000"));
        var batch = await host.AddStatementAsync(await host.UploadAsync(StatementCsv + "\n", "two.csv"), Account("1000"));
        var row = (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().First().GetProperty("row");
        Assert.Equal("duplicate", row.GetProperty("status").GetString(), ignoreCase: true);
        var url = $"/api/imports/rows/{row.GetProperty("id").GetGuid()}/post";

        var refused = await host.PostResponseAsync(url, new { categoryAccountId = Account("5") });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var posted = await host.PostResponseAsync(url, new { categoryAccountId = Account("5"), allowDuplicate = true });
        Assert.True(posted.IsSuccessStatusCode, await TestHost.BodyAsync(posted));
    }

    [Fact]
    public async Task Discarding_an_import_frees_every_copy_of_its_paper()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "1000").GetProperty("accountId").GetGuid();
        var first = await host.UploadAsync(StatementCsv, "dup1.csv");
        var waiting = await host.UploadAsync(StatementCsv, "dup2.csv");
        var batch = await host.AddStatementAsync(first, bank);
        Assert.Equal("Duplicate", await StatusAsync(waiting));

        Assert.True((await host.GetAsync($"/api/papers/{first}/review")).GetProperty("alreadyAdded").GetBoolean());
        await host.PostAsync($"/api/imports/{batch}/discard", new { });

        // Nothing of the original is in the books now, even while no account is picked.
        Assert.False((await host.GetAsync($"/api/papers/{first}/review")).GetProperty("alreadyAdded").GetBoolean());
        Assert.Equal("Needs you", await StatusAsync(waiting));
        var later = await host.UploadAsync(StatementCsv, "dup3.csv");
        Assert.Equal("Needs you", await StatusAsync(later));

        await host.AddStatementAsync(later, bank);

        Assert.Equal("Duplicate", await StatusAsync(waiting));
        await host.PostAsync($"/api/papers/{waiting}/kind", new { kindId = "statement" });
        foreach (var copy in new[] { first, waiting })
            Assert.Equal(HttpStatusCode.BadRequest,
                (await host.PostResponseAsync($"/api/papers/{copy}/add", new { bankAccountId = bank })).StatusCode);

        async Task<string?> StatusAsync(Guid id) => (await host.GetAsync("/api/papers")).EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == id).GetProperty("status").GetString();
    }

    /// <summary>BG-301: a copy an older version flagged for no reason can still be added.</summary>
    [Fact]
    public async Task A_stale_duplicate_flag_from_an_older_version_does_not_block_add()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "1000").GetProperty("accountId").GetGuid();
        await host.UploadAsync(StatementCsv, "january.csv");
        var second = await host.UploadAsync(StatementCsv, "january-again.csv");
        await host.WithServicesAsync(async services =>
        {
            var store = services.GetRequiredService<Application.Papers.Ports.IPaperStore>();
            var paper = (await store.FindAsync(second))!;
            (paper.IsDuplicate, paper.Status, paper.ErrorMessage) = (true, "Duplicate", "Same content as january.csv.");
            await store.SaveChangesAsync();
            return 0;
        });

        await host.AddStatementAsync(second, bank);

        Assert.Single((await host.GetAsync("/api/imports")).EnumerateArray());
    }

    [Fact]
    public async Task Duplicate_paper_refused_at_add_with_already_added_message()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        // The same content dropped twice: the second inbox row is flagged Duplicate.
        var first = await host.UploadAsync(StatementCsv, "january.csv");
        await MarkAddedAsync(host, first);
        var second = await host.UploadAsync(StatementCsv, "january.csv");
        var inbox = await host.GetAsync("/api/papers");
        var duplicate = inbox.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == second);
        Assert.Equal("Duplicate", duplicate.GetProperty("status").GetString());

        // The first paper adds normally; its confirmed layout is now on file.
        await host.AddStatementAsync(first, bank);

        // The second paper, opened the way the screen opens it after the first add: confirming
        // the kind matches the confirmed layout (same content, same headers), so it goes straight
        // to review with the Duplicate flag still on the row.
        var kind = await host.PostAsync($"/api/papers/{second}/kind", new { kindId = "statement" });
        Assert.Equal("done", kind.GetProperty("layoutStage").GetString());

        var add = await host.PostResponseAsync($"/api/papers/{second}/add", new { bankAccountId = bank });

        Assert.Equal(HttpStatusCode.BadRequest, add.StatusCode);
        var body = await TestHost.BodyAsync(add);
        Assert.Contains("already added on", body, StringComparison.OrdinalIgnoreCase);

        // No second batch was staged — there is no "Post anyway" route around the refusal.
        var imports = await host.GetAsync("/api/imports");
        Assert.Single(imports.EnumerateArray());
    }

    /// <summary>
    /// BG-220: a second copy of the same bytes always gets the duplicate badge, whatever the
    /// file's extension. A .qfx statement is stored under .qfx but its format reads back as
    /// ofx, whose canonical extension is .ofx — the scan used to never find its bytes, so the
    /// second copy arrived with no badge.
    /// </summary>
    [Fact]
    public async Task A_second_copy_of_the_same_qfx_bytes_gets_the_duplicate_badge()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var first = await host.UploadAsync(StatementQfx, "january.qfx");
        await MarkAddedAsync(host, first);
        var second = await host.UploadAsync(StatementQfx, "january.qfx");

        var inbox = await host.GetAsync("/api/papers");
        var original = inbox.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == first);
        var duplicate = inbox.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == second);
        Assert.Equal("Ready", original.GetProperty("status").GetString());
        Assert.Equal("Duplicate", duplicate.GetProperty("status").GetString());
    }

    /// <summary>
    /// BG-182 bypass: the second drop of the same CSV is flagged Duplicate at ingest, but saving
    /// a fresh layout on it used to overwrite the status word and let the Add stage a second
    /// batch. The flag now lives on its own bool, so the Add is refused either way.
    /// </summary>
    [Fact]
    public async Task Duplicate_paper_with_a_fresh_saved_layout_is_still_refused_at_add()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        // The same content dropped twice: the second inbox row is flagged Duplicate.
        var first = await host.UploadAsync(StatementCsv, "january.csv");
        await MarkAddedAsync(host, first);
        var second = await host.UploadAsync(StatementCsv, "january.csv");
        var inbox = await host.GetAsync("/api/papers");
        Assert.Equal("Duplicate", inbox.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == second)
            .GetProperty("status").GetString());

        // The bypass path: no template exists yet, so the second paper takes the fresh-layout
        // road — confirm the kind, then save a brand-new template on it.
        await host.PostAsync($"/api/papers/{second}/kind", new { kindId = "statement" });
        var preview = await host.GetAsync($"/api/papers/{second}/preview?rows=50");
        var table = preview.GetProperty("tables").EnumerateArray()
            .OrderByDescending(t => t.GetProperty("rows").GetArrayLength())
            .Select(t => t.GetProperty("headers").EnumerateArray().Select(h => (h.GetString() ?? "").ToLowerInvariant()).ToList())
            .First();
        var fieldMap = new Dictionary<string, object?>();
        foreach (var (field, words) in new[]
                 {
                     ("date", new[] { "date" }),
                     ("description", new[] { "description", "details" }),
                     ("amount", new[] { "amount" }),
                 })
        {
            var column = table.FindIndex(header => words.Any(word => header.Contains(word)));
            Assert.True(column >= 0, $"no {field} column among [{string.Join(", ", table)}]");
            fieldMap[field] = new { column };
        }
        await host.PostAsync($"/api/papers/{second}/template", new
        {
            templateId = (Guid?)null,
            name = "Fresh layout on the duplicate",
            fieldMap,
            options = (object?)null,
        });

        // The inbox still shows the duplicate word — saving the layout must not launder it.
        var afterSave = await host.GetAsync("/api/papers");
        Assert.Equal("Duplicate", afterSave.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == second)
            .GetProperty("status").GetString());

        // The Add is refused all the same, and no second batch is staged.
        var add = await host.PostResponseAsync($"/api/papers/{second}/add", new { bankAccountId = bank });
        Assert.Equal(HttpStatusCode.BadRequest, add.StatusCode);
        var body = await TestHost.BodyAsync(add);
        Assert.Contains("already added on", body, StringComparison.OrdinalIgnoreCase);

        var imports = await host.GetAsync("/api/imports");
        Assert.Empty(imports.EnumerateArray());

        // The first paper still adds normally afterwards — the refusal is about the duplicate,
        // not about the fresh template poisoned the pipeline.
        await host.AddStatementAsync(first, bank);
        var importsAfter = await host.GetAsync("/api/imports");
        Assert.Single(importsAfter.EnumerateArray());
    }
}
