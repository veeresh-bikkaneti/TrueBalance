using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-179 backend half and BG-190 backend guard, through the real HTTP host from fresh seeded books.
/// A paper the person leaves out on purpose is stored on the paper, so the server counts it as
/// handled: the year close needs no allow-unimported override for it. A paper whose stage is already
/// Done is refused at Add, so the same rows can never be staged twice.
/// </summary>
public sealed class LeftOutAndAddOnceRouteTests : IDisposable
{
    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        01/10/2026,Office supplies,-500.00,695.50
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-left-out", Guid.NewGuid().ToString("N"));

    public LeftOutAndAddOnceRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Left_out_paper_lets_the_year_close_without_the_allow_unimported_override()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(StatementCsv, "january.csv");

        // Without the flag the close is still refused and names the paper: the unimported rule holds.
        var refused = await host.PostResponseAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = false });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("not imported yet", await TestHost.BodyAsync(refused), StringComparison.OrdinalIgnoreCase);

        // BG-228: leaving a paper out now requires a short reason.
        var noReason = await host.PostResponseAsync($"/api/papers/{paper}/left-out", new { leftOut = true });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Contains("reason", await TestHost.BodyAsync(noReason), StringComparison.OrdinalIgnoreCase);

        // The person says the paper is left out on purpose, with a reason. The flag and reason are stored.
        var leftOut = await host.PostAsync($"/api/papers/{paper}/left-out", new { leftOut = true, reason = "Personal, not business" });
        Assert.True(leftOut.GetProperty("leftOutOnPurpose").GetBoolean());
        Assert.Equal("Left out", leftOut.GetProperty("status").GetString());
        var inbox = await host.GetAsync("/api/papers");
        var row = inbox.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == paper);
        Assert.True(row.GetProperty("leftOutOnPurpose").GetBoolean());
        Assert.Equal("Left out", row.GetProperty("status").GetString());

        // The same close now goes through with no override: a left-out paper is handled on the server.
        var closed = await host.PostResponseAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = false });
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
    }

    /// <summary>
    /// BG-253: the leave-out route is the contract the close screen must call. The body is
    /// { leftOut, reason }, an empty reason writes no audit row, and the PaperLeftOut row
    /// exists while the year is still open — before lock is allowed.
    /// </summary>
    [Fact]
    public async Task Leave_out_audit_row_exists_before_the_year_lock_is_allowed()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(StatementCsv, "january.csv");

        var refused = await host.PostResponseAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = false });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var noReason = await host.PostResponseAsync($"/api/papers/{paper}/left-out", new { leftOut = true, reason = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        var before = (await host.GetAsync("/api/ledger/audit")).EnumerateArray().ToList();
        Assert.DoesNotContain(before, row => row.GetProperty("action").GetString() == "PaperLeftOut");

        var leftOut = await host.PostAsync($"/api/papers/{paper}/left-out", new { leftOut = true, reason = "Personal, not business" });
        Assert.True(leftOut.GetProperty("leftOutOnPurpose").GetBoolean());
        Assert.Equal("Left out", leftOut.GetProperty("status").GetString());

        var audit = (await host.GetAsync("/api/ledger/audit")).EnumerateArray();
        var row = Assert.Single(audit, entry => entry.GetProperty("action").GetString() == "PaperLeftOut");
        Assert.Equal("paper left out of the books on purpose", row.GetProperty("details").GetString());

        var periods = (await host.GetAsync("/api/ledger/periods")).EnumerateArray().ToList();
        Assert.All(periods, period => Assert.False(period.GetProperty("isLocked").GetBoolean()));

        var closed = await host.PostResponseAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = false });
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
    }

    /// <summary>
    /// BG-228: a paper left out can be put back while the books are open, and the put-back is
    /// refused once a year is locked, so a closed year cannot change.
    /// </summary>
    [Fact]
    public async Task Put_back_is_refused_once_a_year_is_locked()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(StatementCsv, "january.csv");

        await host.PostAsync($"/api/papers/{paper}/left-out", new { leftOut = true, reason = "Duplicate of another file" });

        // Put back while the books are open: the paper returns to the inbox.
        var putBack = await host.PostAsync($"/api/papers/{paper}/left-out", new { leftOut = false });
        Assert.False(putBack.GetProperty("leftOutOnPurpose").GetBoolean());

        // Leave it out again, close the year, then the put-back is refused in a plain sentence.
        await host.PostAsync($"/api/papers/{paper}/left-out", new { leftOut = true, reason = "Duplicate of another file" });
        var closed = await host.PostResponseAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = false });
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        var refused = await host.PostResponseAsync($"/api/papers/{paper}/left-out", new { leftOut = false });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("locked", await TestHost.BodyAsync(refused), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// BG-190 as tightened by BG-219: a second Add on a paper already added is a no-op that
    /// answers with the batch the rows already live in — never a refusal dead end, and never
    /// a second batch of the same rows.
    /// </summary>
    [Fact]
    public async Task Add_on_an_already_added_paper_is_a_noop_that_answers_the_existing_batch()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        var batch = await host.AddStatementAsync(paper, bank);

        // A second Add through the API, not the screen: answered with the existing batch, and
        // no second batch is staged.
        var again = await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });

        Assert.Equal("import", again.GetProperty("destination").GetString());
        Assert.Equal(batch, again.GetProperty("batchId").GetGuid());
        var imports = await host.GetAsync("/api/imports");
        Assert.Single(imports.EnumerateArray());
    }
}
