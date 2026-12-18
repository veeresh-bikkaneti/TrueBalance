using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// The W1c money path, end to end over HTTP on the real host: a statement CSV paper becomes an
/// inbox row, previews, adds to a staged batch, posts every clean row (what Post all does), lands
/// in the bank register, and the trial balance balances. This is the path BG-134/BG-127/BG-128
/// each broke at a different link; the wire values asserted here are the camelCase contract.
/// </summary>
public sealed class MoneyPathTests : IDisposable
{
    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        01/10/2026,Office supplies,-500.00,695.50
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-money-path", Guid.NewGuid().ToString("N"));

    public MoneyPathTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Csv_paper_to_inbox_to_preview_to_post_all_to_register_and_a_balanced_trial_balance()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = await host.FirstAccountAsync("asset");
        var supplies = await host.FirstAccountAsync("expense");

        // 1. The paper lands in the inbox with the camelCase stages the screen compares (BG-134).
        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        var inbox = await host.GetAsync("/api/papers");
        var row = inbox.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == paper);
        Assert.Equal("csv", row.GetProperty("format").GetString());
        Assert.Equal("needsYou", row.GetProperty("identify").GetString());

        // 2. The preview answers with its rows, not a serialized task (BG-127).
        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=12");
        Assert.True(preview.GetProperty("tables")[0].GetProperty("rows").GetArrayLength() >= 3);

        // 3. Kind, layout and Add turn it into a staged batch (BG-128).
        var batch = await host.AddStatementAsync(paper, bank);
        var batches = await host.GetAsync("/api/imports");
        Assert.Equal("staged", batches.EnumerateArray().Single(b => b.GetProperty("id").GetGuid() == batch)
            .GetProperty("status").GetString());

        // 4. Post all: every clean money-out row posts, the way SortScreen loops the row post route.
        var rows = await host.GetAsync($"/api/imports/{batch}/rows");
        var posted = 0;
        foreach (var envelope in rows.EnumerateArray())
        {
            var stagedRow = envelope.GetProperty("row");
            Assert.Equal("pending", stagedRow.GetProperty("status").GetString());
            if (stagedRow.GetProperty("amount").GetDecimal() >= 0) continue;
            await host.PostAsync($"/api/imports/rows/{stagedRow.GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = supplies, reviewed = true });
            posted++;
        }
        Assert.Equal(2, posted);

        // 5. The register shows the posted rows on the bank account.
        var register = await host.GetAsync($"/api/ledger/accounts/{bank}/register");
        var entries = register.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, e => e.GetProperty("memo").GetString() == "Coffee shop");
        Assert.Contains(entries, e => e.GetProperty("memo").GetString() == "Office supplies");

        // 6. The trial balance balances: total debits equal total credits, and not at zero.
        var trial = await host.GetAsync("/api/reports/trial-balance?year=2026&format=json");
        var report = trial.GetProperty("report");
        var total = report.GetProperty("rows").EnumerateArray().Last();
        var debits = total[3].GetString();
        var credits = total[4].GetString();
        Assert.Equal(debits, credits);
        Assert.NotEqual("0.00", debits);
    }
}
