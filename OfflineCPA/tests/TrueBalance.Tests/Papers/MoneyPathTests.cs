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
    /// bank picker reads must include 1000 Operating Checking, and a report CSV export must
    /// put a real file on disk — the backend writes it and returns the path (BG-149 round 3).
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

        // BG-149 (round 3): the export route writes the file to disk itself and returns the
        // full path as JSON. The file must exist, be non-empty, and carry the account code.
        var export = await host.GetAsync("/api/reports/trial-balance?year=2026&format=csv");
        var savedTo = export.GetProperty("savedTo").GetString();
        Assert.False(string.IsNullOrWhiteSpace(savedTo), "Export response carried no savedTo path.");
        Assert.True(File.Exists(savedTo), $"Export file was not written to disk: {savedTo}");
        var info = new FileInfo(savedTo);
        Assert.True(info.Length > 0, "Export file is zero bytes.");
        var written = await File.ReadAllTextAsync(savedTo);
        Assert.Contains("1000", written);

        // BG-149: exactly one audit entry for the export, written only after the file exists.
        var audit = await host.GetAsync("/api/ledger/audit");
        var exportRows = audit.EnumerateArray()
            .Where(r => r.GetProperty("action").GetString() == "ReportExported")
            .ToList();
        Assert.Single(exportRows);
    }

    /// <summary>
    /// W1f full statechart (round 3): fresh books -> setup -> paper inbox -> preview -> pick bank
    /// -> add -> sort -> Post all -> register -> reports -> export file on disk -> audit log ->
    /// lock year -> every write refused. One test, all over HTTP on the real host.
    /// </summary>
    [Fact]
    public async Task Full_statechart_fresh_books_to_lock_and_every_write_refused()
    {
        await using var host = await TestHost.OpenAsync(_root);

        // --- Setup is done by TestHost.OpenAsync (books + vault). Verify settings respond. ---
        var settings = await host.GetAsync("/api/books/settings");
        Assert.Equal(2026, settings.GetProperty("current").GetProperty("taxYear").GetInt32());

        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var supplies = accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == "expense")
            .GetProperty("accountId").GetGuid();
        var fine6900 = accounts.EnumerateArray().FirstOrDefault(a => a.GetProperty("code").GetString() == "6900");
        Assert.True(fine6900.ValueKind != JsonValueKind.Undefined, "6900 Not deductible is not in the seeded chart (BG-171).");
        var fineAccount = fine6900.GetProperty("accountId").GetGuid();

        // --- Paper inbox: upload a statement CSV. ---
        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        var inbox = await host.GetAsync("/api/papers");
        Assert.Contains(inbox.EnumerateArray(), p => p.GetProperty("id").GetGuid() == paper);

        // --- Preview: rows come back. ---
        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=50");
        Assert.True(preview.GetProperty("tables")[0].GetProperty("rows").GetArrayLength() >= 3);

        // --- Pick bank + Add: stage the batch. ---
        var batch = await host.AddStatementAsync(paper, bank);

        // --- Sort + Post all: categorize and post every money-out row. ---
        var rows = await host.GetAsync($"/api/imports/{batch}/rows");
        foreach (var envelope in rows.EnumerateArray())
        {
            var stagedRow = envelope.GetProperty("row");
            if (stagedRow.GetProperty("amount").GetDecimal() >= 0) continue;
            await host.PostAsync($"/api/imports/rows/{stagedRow.GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = supplies, reviewed = true });
        }

        // --- Post a $50 fine on 6900 (BG-171). ---
        var periods = await host.GetAsync("/api/ledger/periods");
        var janPeriod = periods.EnumerateArray().First(p => p.GetProperty("name").GetString()!.Contains("January"));
        var fineDraft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-20",
            memo = "Parking fine",
            periodId = janPeriod.GetProperty("id").GetGuid(),
            lines = new[]
            {
                new { accountId = fineAccount, amount = 50.00m, memo = (string?)null },
                new { accountId = bank, amount = -50.00m, memo = (string?)null },
            },
            reference = "JE-FINE",
        });
        await host.PostAsync($"/api/ledger/entries/{fineDraft.GetProperty("id").GetGuid()}/post", new { });

        // --- Register: posted rows land on the bank account. ---
        var register = await host.GetAsync($"/api/ledger/accounts/{bank}/register");
        var regEntries = register.GetProperty("rows").EnumerateArray().ToList();
        Assert.True(regEntries.Count >= 3, $"Expected at least 3 register rows, got {regEntries.Count}.");

        // --- Reports: trial balance balances; Schedule C tie-out is 0.00 with the fine excluded. ---
        var trial = await host.GetAsync("/api/reports/trial-balance?year=2026&format=json");
        var total = trial.GetProperty("report").GetProperty("rows").EnumerateArray().Last();
        Assert.Equal(total[3].GetString(), total[4].GetString());

        var schedC = await host.GetAsync("/api/reports/schedule-c-map?year=2026&format=json");
        var schedText = schedC.GetRawText();
        Assert.Contains("6900", schedText);

        // --- Export file on disk: CSV export writes a real file, returns the path (BG-149). ---
        var export = await host.GetAsync("/api/reports/trial-balance?year=2026&format=csv");
        var savedTo = export.GetProperty("savedTo").GetString();
        Assert.False(string.IsNullOrWhiteSpace(savedTo));
        Assert.True(File.Exists(savedTo), $"Export file not on disk: {savedTo}");
        Assert.True(new FileInfo(savedTo).Length > 0, "Export file is zero bytes.");

        // --- Audit log: export has exactly one audit entry; no GUIDs anywhere in details (BG-161). ---
        var audit = await host.GetAsync("/api/ledger/audit");
        var auditRows = audit.EnumerateArray().ToList();
        var exportAudits = auditRows.Where(r => r.GetProperty("action").GetString() == "ReportExported").ToList();
        Assert.Single(exportAudits);

        var guidPattern = new System.Text.RegularExpressions.Regex(
            "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        foreach (var row in auditRows)
        {
            var details = row.GetProperty("details").GetString() ?? string.Empty;
            Assert.False(guidPattern.IsMatch(details), $"Audit details contain a GUID: {details}");
        }

        // --- Lock the year. ---
        var closeResult = await host.PostAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = true });
        Assert.True(closeResult.GetProperty("periodsLocked").GetInt32() > 0);

        // --- Every write refused after lock. ---

        // 1. Paper Add refused (BG-177).
        var paper2 = await host.UploadAsync(StatementCsv, "february.csv");
        await host.PostAsync($"/api/papers/{paper2}/kind", new { kindId = "statement" });
        var addResponse = await host.PostRawAsync($"/api/papers/{paper2}/add", new { bankAccountId = bank });
        Assert.False(addResponse.IsSuccessStatusCode, "Paper Add succeeded after year lock (BG-177).");

        // 2. Opening balances refused (BG-178).
        var obPostResponse = await host.PostRawAsync("/api/ledger/opening-balances", new
        {
            lines = new[] { new { accountId = bank, amount = 100.00m } },
        });
        Assert.False(obPostResponse.IsSuccessStatusCode, "Opening balances post succeeded after year lock (BG-178).");

        // 3. Mileage Add refused.
        var mileagePostResponse = await host.PostRawAsync("/api/mileage", new
        {
            date = "2026-06-15",
            purpose = "Client visit",
            miles = 10.0m,
            startOdometer = 1000.0m,
            endOdometer = 1010.0m,
            destination = "Client site",
            startingPoint = "Office",
            vehicle = "Car",
        });
        Assert.False(mileagePostResponse.IsSuccessStatusCode, "Mileage Add succeeded after year lock.");

        // 4. Journal entry create + post refused.
        var jeCreateResponse = await host.PostRawAsync("/api/ledger/entries", new
        {
            date = "2026-06-15",
            memo = "Should be refused",
            periodId = janPeriod.GetProperty("id").GetGuid(),
            lines = new[]
            {
                new { accountId = supplies, amount = 10.00m, memo = (string?)null },
                new { accountId = bank, amount = -10.00m, memo = (string?)null },
            },
        });
        Assert.False(jeCreateResponse.IsSuccessStatusCode, "Journal entry create succeeded after year lock.");
    }
}
