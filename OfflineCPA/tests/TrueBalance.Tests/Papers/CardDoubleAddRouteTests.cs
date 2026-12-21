using System.Net;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-219 (round 11): a card statement's rows must never be stranded. A double submit
/// left the paper marked added with its 7 rows in no batch, no register and no expense
/// list, and the screen showed "This paper was already added" with Add disabled for good.
/// These route tests run on the real HTTP host from fresh seeded books, with a round 10
/// style card statement (owed running balance) against the seeded credit card account.
/// </summary>
public sealed class CardDoubleAddRouteTests
{
    /// <summary>Owed convention: previous balance minus the signed amount is this balance.</summary>
    private const string CardCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Office supplies,-42.10,42.10
        01/03/2026,Software subscription,-15.00,57.10
        01/05/2026,Client refund,20.00,37.10
        01/08/2026,Team lunch,-63.55,100.65
        01/09/2026,Parking,-12.00,112.65
        01/12/2026,Road tolls,-8.40,121.05
        01/15/2026,Annual fee,-25.00,146.05
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-card-double-add", Guid.NewGuid().ToString("N"));

    public CardDoubleAddRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<(TestHost Host, Guid Paper, Guid Card)> WalkToChecksAsync()
    {
        var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var card = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "2300")
            .GetProperty("accountId").GetGuid();
        var paper = await host.UploadAsync(CardCsv, "card-january.csv");
        await host.SaveStatementTemplateAsync(paper);
        return (host, paper, card);
    }

    private static async Task<(int Count, int Rows)> BatchShapeAsync(TestHost host)
    {
        var batches = await host.GetAsync("/api/imports");
        var count = 0;
        var rows = 0;
        foreach (var batch in batches.EnumerateArray())
        {
            count++;
            rows += (await host.GetAsync($"/api/imports/{batch.GetProperty("id").GetGuid()}/rows")).GetArrayLength();
        }
        return (count, rows);
    }

    /// <summary>The QA trigger: a paper whose first add succeeded, then two Add calls fired back to back.</summary>
    [Fact]
    public async Task Two_adds_after_a_first_add_never_strand_rows()
    {
        var (host, paper, card) = await WalkToChecksAsync();
        var firstBatch = await host.AddStatementAsync(paper, card);

        var firstTask = host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = card });
        var secondTask = host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = card });
        await Task.WhenAll(firstTask, secondTask);
        var first = firstTask.Result;
        var second = secondTask.Result;

        Assert.False((int)first.StatusCode >= 500, $"first retry answered {(int)first.StatusCode}: {await TestHost.BodyAsync(first)}");
        Assert.False((int)second.StatusCode >= 500, $"second retry answered {(int)second.StatusCode}: {await TestHost.BodyAsync(second)}");
        var (batches, rows) = await BatchShapeAsync(host);
        Assert.Equal(1, batches);
        Assert.Equal(7, rows);
    }

    /// <summary>The double submit from a paper never added before: exactly one batch, all 7 rows in it.</summary>
    [Fact]
    public async Task Double_submitted_first_add_stages_every_row_exactly_once()
    {
        var (host, paper, card) = await WalkToChecksAsync();

        var firstTask = host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = card });
        var secondTask = host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = card });
        await Task.WhenAll(firstTask, secondTask);
        var first = firstTask.Result;
        var second = secondTask.Result;

        Assert.False((int)first.StatusCode >= 500, $"first add answered {(int)first.StatusCode}: {await TestHost.BodyAsync(first)}");
        Assert.False((int)second.StatusCode >= 500, $"second add answered {(int)second.StatusCode}: {await TestHost.BodyAsync(second)}");
        var (batches, rows) = await BatchShapeAsync(host);
        Assert.Equal(1, batches);
        Assert.Equal(7, rows);
    }

    /// <summary>An added paper whose rows are gone must be recoverable, not a dead end (spec c).</summary>
    [Fact]
    public async Task An_added_paper_whose_batch_was_discarded_can_add_again()
    {
        var (host, paper, card) = await WalkToChecksAsync();
        var batch = await host.AddStatementAsync(paper, card);
        await host.PostAsync($"/api/imports/{batch}/discard", new { });

        // The discard leaves the batch queued with no live rows: the paper's rows are nowhere.
        var (batches, rows) = await BatchShapeAsync(host);
        Assert.Equal(1, batches);
        Assert.Equal(0, rows);

        var again = await host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = card });
        Assert.False((int)again.StatusCode >= 500, $"recovery add answered {(int)again.StatusCode}: {await TestHost.BodyAsync(again)}");
        Assert.True(again.IsSuccessStatusCode, $"recovery add answered {(int)again.StatusCode}: {await TestHost.BodyAsync(again)}");
        var (_, rows2) = await BatchShapeAsync(host);
        Assert.Equal(7, rows2);
    }

    /// <summary>
    /// Recovery runs every check except the already-added one: a duplicate paper that sits in
    /// the stranded state (marked added, no rows anywhere) is still refused at Add. The state
    /// is seeded directly, because no route can produce it — a duplicate is refused before it
    /// could ever be marked added.
    /// </summary>
    [Fact]
    public async Task A_recovered_duplicate_paper_is_still_refused()
    {
        var (host, paper, card) = await WalkToChecksAsync();
        await host.AddStatementAsync(paper, card);

        // A second paper with the same bytes: ingest flags it Duplicate.
        var duplicate = await host.UploadAsync(CardCsv, "card-january-again.csv");
        await host.PostAsync($"/api/papers/{duplicate}/kind", new { kindId = "statement" });

        var copyId = await host.WithServicesAsync(async services =>
        {
            var store = services.GetRequiredService<IPaperStore>();
            var original = await store.FindAsync(paper) ?? throw new InvalidOperationException("seed paper missing");
            var copy = new PaperRecord
            {
                Id = Guid.NewGuid(),
                FileName = original.FileName,
                Format = original.Format,
                CreatedUtc = original.CreatedUtc,
                ReadStage = PaperStageState.Done,
                MaskStage = PaperStageState.Done,
                IdentifyStage = PaperStageState.Done,
                LayoutStage = PaperStageState.Done,
                ReadyStage = PaperStageState.Done,
                Status = "Ready",
                KindId = "statement",
                TemplateId = original.TemplateId,
                MaskedModelJson = original.MaskedModelJson,
                IsDuplicate = true,
                ErrorMessage = $"Same content as {original.FileName}.",
            };
            await store.AddAsync(copy);
            await store.SaveChangesAsync();
            return copy.Id;
        });

        var refused = await host.PostResponseAsync($"/api/papers/{copyId}/add", new { bankAccountId = card });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("already added on", await TestHost.BodyAsync(refused), StringComparison.OrdinalIgnoreCase);
        var (_, rows) = await BatchShapeAsync(host);
        Assert.Equal(7, rows);
    }

    /// <summary>Recovery still holds the kind's own check: no bank account picked, no re-stage.</summary>
    [Fact]
    public async Task A_recovered_paper_with_no_account_picked_is_refused()
    {
        var (host, paper, card) = await WalkToChecksAsync();
        var batch = await host.AddStatementAsync(paper, card);
        await host.PostAsync($"/api/imports/{batch}/discard", new { });

        var refused = await host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = (Guid?)null });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Pick the bank account", await TestHost.BodyAsync(refused), StringComparison.OrdinalIgnoreCase);
        var (_, rows) = await BatchShapeAsync(host);
        Assert.Equal(0, rows);
    }

    /// <summary>Card side gate: the round 10 path end to end, register against statement balance at 0.00.</summary>
    [Fact]
    public async Task Card_statement_round_trip_ties_the_card_register_to_the_statement()
    {
        var (host, paper, card) = await WalkToChecksAsync();
        var batch = await host.AddStatementAsync(paper, card);

        // Sort and post: every row posts, purchases to the one expense account.
        var supplies = await host.FirstAccountAsync("expense");
        var rows = await host.GetAsync($"/api/imports/{batch}/rows");
        foreach (var envelope in rows.EnumerateArray())
        {
            await host.PostAsync($"/api/imports/rows/{envelope.GetProperty("row").GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = supplies, reviewed = true });
        }

        // The register's closing balance against the statement's closing balance: 0.00 apart.
        var register = await host.GetAsync($"/api/ledger/accounts/{card}/register");
        var closing = register.GetProperty("rows").EnumerateArray()
            .LastOrDefault().GetProperty("balance").GetDecimal();
        var gap = Math.Abs(Math.Abs(closing) - 146.05m);
        Assert.True(gap == 0.00m, $"card register closed at {closing}; statement says 146.05 owed; gap {gap:0.00}");
    }
}
