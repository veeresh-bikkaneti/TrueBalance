using System.Text.RegularExpressions;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-161 round 3, through the real HTTP host from fresh seeded books: the audit log the screen
/// renders carries human words only. After several real actions (a posted journal entry, a report
/// export, a paper add, a period lock), no row's details may contain a raw GUID.
/// </summary>
public sealed class AuditNoGuidRouteTests : IDisposable
{
    private static readonly Regex GuidPattern = new(
        @"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        """;

    private const string ExpenseReportCsv = """
        Date,Paid To,Amount,Purpose,Paid With,Receipt
        01/04/2026,Office supplies store,45.20,Printer paper,Cash,no
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-audit-noguid", Guid.NewGuid().ToString("N"));

    public AuditNoGuidRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Audit_log_details_contain_no_guid_pattern()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var revenue = accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == "revenue")
            .GetProperty("accountId").GetGuid();

        // 1. Post a journal entry (draft + post).
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "Audit scan entry",
            lines = new[]
            {
                new { accountId = bank, amount = 100.00m },
                new { accountId = revenue, amount = -100.00m },
            },
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");

        // 2. Export a report (writes a ReportExported row).
        await host.GetAsync("/api/reports/trial-balance?year=2026&format=csv");

        // 3. Add a paper all the way to a staged batch.
        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        await host.AddStatementAsync(paper, bank);

        // 4. Lock a period.
        var periods = await host.GetAsync("/api/ledger/periods");
        var january = periods.EnumerateArray()
            .First(p => p.GetProperty("name").GetString() == "January 2026");
        await host.PostAsync($"/api/ledger/periods/{january.GetProperty("id").GetGuid()}/lock");

        // Every row's details, across every action type above, must be human words only.
        var audit = await host.GetAsync("/api/ledger/audit");
        // Without the "Z" the screen reads the stored UTC time as local time.
        Assert.All(audit.EnumerateArray(), row => Assert.EndsWith("Z", row.GetProperty("occurredAtUtc").GetString()));
        var rows = audit.EnumerateArray().ToList();
        Assert.NotEmpty(rows);

        var offenders = new List<string>();
        foreach (var row in rows)
        {
            var details = row.GetProperty("details").GetString() ?? string.Empty;
            if (GuidPattern.IsMatch(details))
            {
                offenders.Add($"{row.GetProperty("action").GetString()}: {details}");
            }
        }

        Assert.True(offenders.Count == 0,
            "Audit details contained raw GUIDs: " + string.Join(" | ", offenders));
    }

    /// <summary>
    /// BG-161: the expense, trip and vendor-payment rows are the ones that used to leak raw
    /// GUIDs. Create each through the real routes, then scan every audit row again.
    /// </summary>
    [Fact]
    public async Task Expense_trip_and_vendor_payment_rows_contain_no_guid_pattern()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var expense = accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == "expense")
            .GetProperty("accountId").GetGuid();

        // 1. A trip by hand, then deleted: TripCreated and the deleted-trip row.
        var trip = await host.PostAsync("/api/mileage", new
        {
            date = "2026-01-15",
            purpose = "Client visit",
            miles = 12.5m,
            startOdometer = 0m,
            endOdometer = 0m,
            destination = "Client office",
            startingPoint = "Home",
            vehicle = "Sedan",
        });
        var deleteTrip = await host.DeleteResponseAsync($"/api/mileage/{trip.GetProperty("id").GetGuid()}");
        Assert.True(deleteTrip.IsSuccessStatusCode, $"Trip delete answered {(int)deleteTrip.StatusCode}.");

        // 2. An expense through the paper pipeline: ExpenseCreated rows.
        var paper = await host.UploadAsync(ExpenseReportCsv, "expenses.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "expense-report" });
        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=50");
        var table = preview.GetProperty("tables").EnumerateArray()
            .OrderByDescending(t => t.GetProperty("rows").GetArrayLength())
            .Select(t => t.GetProperty("headers").EnumerateArray().Select(h => (h.GetString() ?? "").ToLowerInvariant()).ToList())
            .First();
        var fieldMap = new Dictionary<string, object?>();
        foreach (var (field, words) in new[]
                 {
                     ("date", new[] { "date" }),
                     ("paidTo", new[] { "paid to", "payee" }),
                     ("amount", new[] { "amount" }),
                     ("purpose", new[] { "purpose" }),
                     ("paidWith", new[] { "paid with" }),
                     ("receipt", new[] { "receipt" }),
                 })
        {
            var column = table.FindIndex(header => words.Any(word => header.Contains(word)));
            Assert.True(column >= 0, $"no {field} column among [{string.Join(", ", table)}]");
            fieldMap[field] = new { column };
        }
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake expense layout",
            fieldMap,
            options = (object?)null,
        });
        await host.PostAsync($"/api/papers/{paper}/add", new { });

        // 3. A vendor payment: a vendor, a posted entry that pays money out of the bank, and the link.
        var vendor = await host.PostAsync("/api/vendors", new
        {
            name = "Fake Vendor 7",
            issue1099 = false,
            taxIdType = (string?)null,
            taxId = (string?)null,
        });
        var vendorId = vendor.GetProperty("id").GetGuid();
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-20",
            memo = "Vendor payment entry",
            lines = new[]
            {
                new { accountId = expense, amount = 100.00m },
                new { accountId = bank, amount = -100.00m },
            },
        });
        var entryId = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{entryId}/post");
        await host.PostAsync($"/api/vendors/{vendorId}/payments", new
        {
            payments = new[] { new { entryId, paidBy = "bankOrCash" } },
        });

        // Every row's details must be human words only — and the rows this test created must
        // actually be in the scan, so a silent skip cannot pass it.
        var audit = await host.GetAsync("/api/ledger/audit");
        var rows = audit.EnumerateArray().ToList();
        Assert.Contains(rows, r => r.GetProperty("action").GetString() == "TripCreated");
        Assert.Contains(rows, r => r.GetProperty("action").GetString() == "ExpenseCreated");
        Assert.Contains(rows, r => r.GetProperty("action").GetString() == "VendorPaymentLinked");

        var offenders = new List<string>();
        foreach (var row in rows)
        {
            var details = row.GetProperty("details").GetString() ?? string.Empty;
            if (GuidPattern.IsMatch(details))
            {
                offenders.Add($"{row.GetProperty("action").GetString()}: {details}");
            }
        }

        Assert.True(offenders.Count == 0,
            "Audit details contained raw GUIDs: " + string.Join(" | ", offenders));
    }
}
