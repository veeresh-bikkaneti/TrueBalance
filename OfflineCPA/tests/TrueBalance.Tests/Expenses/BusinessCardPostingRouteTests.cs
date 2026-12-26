using System.Net;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Expenses;

/// <summary>
/// BG-236 through the real HTTP host from fresh seeded books: a business-card expense with no
/// matching statement line posts Dr the category and Cr the card payable account, and a later
/// card statement import of the same line is treated as already handled — it can be matched to
/// the expense's entry but never posted a second time.
/// </summary>
public sealed class BusinessCardPostingRouteTests : IDisposable
{
    private const string ExpenseReportCsv = """
        Date,Paid To,Amount,Purpose,Paid With
        01/09/2026,Office shop,75.00,Office supplies,Business Card
        """;

    private const string CardStatementCsv = """
        Date,Description,Amount
        01/09/2026,Office shop,-75.00
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-card-posting",
        Guid.NewGuid().ToString("N"));

    public BusinessCardPostingRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static async Task<Guid> AccountByCodeAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    /// <summary>An expense report paper taken all the way to an expense on file, and its id back.</summary>
    private static async Task<Guid> AddCardExpenseAsync(TestHost host)
    {
        var paper = await host.UploadAsync(ExpenseReportCsv, "expenses.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "expense-report" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake expense layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["paidTo"] = new { column = 1 },
                ["amount"] = new { column = 2 },
                ["purpose"] = new { column = 3 },
                ["paidWith"] = new { column = 4 }
            },
            options = (object?)null
        });
        await host.PostAsync($"/api/papers/{paper}/add", new { });
        return (await host.GetAsync("/api/expenses")).EnumerateArray().Single().GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task A_business_card_expense_posts_against_the_picked_card_account()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);

        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
        var posted = await host.PostAsync($"/api/expenses/{expenseId}/post", new { });

        Assert.True(posted.GetProperty("posted").GetBoolean());
        var entryId = posted.GetProperty("entryId").GetGuid();
        var lines = await host.WithServicesAsync(sp =>
        {
            var db = sp.GetRequiredService<OfflineCPADbContext>();
            return Task.FromResult(db.Postings.Where(p => p.JournalEntryId == entryId).ToList()
                .Select(p => (p.AccountId, p.Amount)).ToList());
        });
        // Dr 5800 Supplies 75.00, Cr 2300 Credit Card Payable 75.00.
        Assert.Contains((supplies, 75.00m), lines);
        Assert.Contains((card, -75.00m), lines);
        Assert.Equal(2, lines.Count);

        var audit = await host.WithServicesAsync(sp =>
        {
            var db = sp.GetRequiredService<OfflineCPADbContext>();
            return Task.FromResult(db.LedgerAuditRecords
                .Where(a => a.Action == Domain.Enums.LedgerAction.ExpensePosted).ToList());
        });
        Assert.Contains(audit, a => a.JournalEntryId == entryId);
    }

    /// <summary>BG-292: after a restart import masks a payee the books know, and the guard still has to see it.</summary>
    [Fact]
    public async Task A_card_line_that_arrives_after_a_restart_is_still_seen_as_the_posted_expense()
    {
        Guid entryId, card, supplies;
        await using (var first = await TestHost.OpenAsync(_root))
        {
            supplies = await AccountByCodeAsync(first, "5800");
            card = await AccountByCodeAsync(first, "2300");
            var expenseId = await AddCardExpenseAsync(first);
            await first.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
            entryId = (await first.PostAsync($"/api/expenses/{expenseId}/post", new { })).GetProperty("entryId").GetGuid();
        }

        await using var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/vault/unlock", new { passphrase = "fake passphrase for tests" });
        var paper = await host.UploadAsync(CardStatementCsv, "card-jan.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake card layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 }
            },
            options = (object?)null
        });
        var batchId = (await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = card })).GetProperty("batchId").GetGuid();
        var row = (await host.GetAsync($"/api/imports/{batchId}/rows")).EnumerateArray().Single();

        Assert.Equal(entryId.ToString(), row.GetProperty("bookedEntryId").ToString());
        var refused = await host.PostResponseAsync($"/api/imports/rows/{row.GetProperty("row").GetProperty("id").GetGuid()}/post",
            new { categoryAccountId = supplies });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task A_later_card_statement_line_is_handled_once_not_posted_twice()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
        var posted = await host.PostAsync($"/api/expenses/{expenseId}/post", new { });
        var entryId = posted.GetProperty("entryId").GetGuid();

        // The card statement arrives later, with the same line on the card account.
        var paper = await host.UploadAsync(CardStatementCsv, "card-jan.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake card layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 }
            },
            options = (object?)null
        });
        var added = await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = card });
        var batchId = added.GetProperty("batchId").GetGuid();

        // The review already shows the line as handled by the posted expense.
        var rows = await host.GetAsync($"/api/imports/{batchId}/rows");
        var row = rows.EnumerateArray().Single();
        Assert.Equal(entryId, row.GetProperty("bookedEntryId").GetGuid());
        var rowId = row.GetProperty("row").GetProperty("id").GetGuid();

        // Posting it again is refused: the money is already in the books once.
        var refused = await host.PostResponseAsync($"/api/imports/rows/{rowId}/post",
            new { categoryAccountId = supplies });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("already in your books", await TestHost.BodyAsync(refused), StringComparison.Ordinal);

        // Matching it to the expense's entry marks the row handled and writes no second entry.
        var matched = await host.PostAsync($"/api/imports/rows/{rowId}/match", new { entryId });
        Assert.True(matched.GetProperty("matched").GetBoolean());
        var entryCount = await host.WithServicesAsync(sp =>
            Task.FromResult(sp.GetRequiredService<OfflineCPADbContext>().JournalEntries.Count()));
        Assert.Equal(1, entryCount);
    }
}
