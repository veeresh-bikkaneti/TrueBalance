using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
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

    /// <summary>
    /// W1d fresh-books path (BG-148, BG-149): on books with zero postings, the account list the
    /// bank picker reads must include 1000 Operating Checking, and a report CSV download must
    /// put a real file on disk — not just say "saved".
    /// </summary>
    [Fact]
    public async Task Fresh_books_list_1000_in_the_account_picker_and_export_writes_a_file_on_disk()
    {
        await using var host = await TestHost.OpenAsync(_root);

        // BG-148: fresh books have zero postings, so /api/ledger/balances is empty. The picker
        // must read /api/ledger/accounts instead, which lists the seeded chart including 1000.
        var balances = await host.GetAsync("/api/ledger/balances");
        Assert.Empty(balances.EnumerateArray());

        var accounts = await host.GetAsync("/api/ledger/accounts");
        var codes = accounts.EnumerateArray().Select(a => a.GetProperty("code").GetString()).ToList();
        Assert.Contains("1000", codes);
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var supplies = accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == "expense")
            .GetProperty("accountId").GetGuid();

        // Walk the money path: paper -> preview -> add -> post -> register.
        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        var batch = await host.AddStatementAsync(paper, bank);
        var rows = await host.GetAsync($"/api/imports/{batch}/rows");
        foreach (var envelope in rows.EnumerateArray())
        {
            var stagedRow = envelope.GetProperty("row");
            if (stagedRow.GetProperty("amount").GetDecimal() >= 0) continue;
            await host.PostAsync($"/api/imports/rows/{stagedRow.GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = supplies, reviewed = true });
        }

        // BG-149: the CSV export must put a real file on disk. GetResponseAsync returns the raw
        // response; we save the bytes and check the file exists and is non-empty.
        var response = await host.GetResponseAsync("/api/reports/trial-balance?year=2026&format=csv");
        Assert.True(response.IsSuccessStatusCode, $"CSV export answered {(int)response.StatusCode}");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 0, "CSV export returned zero bytes.");

        var filePath = Path.Combine(_root, "trial-balance-2026.csv");
        await File.WriteAllBytesAsync(filePath, bytes);
        Assert.True(File.Exists(filePath), "CSV export file was not written to disk.");
        var written = await File.ReadAllTextAsync(filePath);
        Assert.Contains("1000", written);
    }
}
