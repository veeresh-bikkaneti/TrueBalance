using Application.Interfaces;
using Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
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

    /// <summary>
    /// W7 F1: books saved before business names stayed readable hold "Office shop" as a name token.
    /// The posted expense must still be seen, and the same statement added again must still be flagged.
    /// </summary>
    [Fact]
    public async Task A_card_line_saved_under_the_old_name_rule_is_still_seen_as_the_posted_expense()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
        var entryId = (await host.PostAsync($"/api/expenses/{expenseId}/post", new { })).GetProperty("entryId").GetGuid();
        var batch = await host.AddStatementAsync(await host.UploadAsync(CardStatementCsv, "card-jan.csv"), card);

        await host.WithServicesAsync(async services =>
        {
            var token = services.GetRequiredService<IPiiMasker>().Mask("Name: Office shop")["Name: ".Length..];
            Assert.StartsWith("[NAME fp:", token);
            var db = services.GetRequiredService<OfflineCPADbContext>();
            var row = db.StagedRows.Single();
            db.Entry(row).Property(r => r.Description).CurrentValue = token;
            db.Entry(row).Property(r => r.MatchKey).CurrentValue = token.ToLowerInvariant();
            return await db.SaveChangesAsync();
        });

        var old = (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single();
        Assert.Equal(entryId.ToString(), old.GetProperty("bookedEntryId").ToString());

        var again = await host.AddStatementAsync(
            await host.UploadAsync(CardStatementCsv + "\n01/20/2026,Paper store,-5.00", "card-jan-again.csv"), card);
        var rows = (await host.GetAsync($"/api/imports/{again}/rows")).EnumerateArray()
            .Select(r => r.GetProperty("row")).ToDictionary(r => r.GetProperty("description").GetString()!, r => r.GetProperty("status").ToString());
        Assert.Equal("duplicate", rows["Office shop"], ignoreCase: true);
        Assert.Equal("pending", rows["Paper store"], ignoreCase: true);
    }

    /// <summary>W7 F1: after a restart the statement still says "Office shop", not a code.</summary>
    [Fact]
    public async Task A_business_payee_stays_readable_after_a_restart()
    {
        await using (var first = await TestHost.OpenAsync(_root)) await AddCardExpenseAsync(first);
        await using var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/vault/unlock", new { passphrase = "fake passphrase for tests" });
        var batch = await host.AddStatementAsync(await host.UploadAsync(CardStatementCsv, "card-jan.csv"), await AccountByCodeAsync(host, "2300"));
        var row = (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single().GetProperty("row");
        Assert.Equal("Office shop", row.GetProperty("description").GetString());
    }

    /// <summary>W7 F3: an expense report is not "100% sure" a receipt.</summary>
    [Fact]
    public async Task An_expense_report_csv_is_suggested_as_an_expense_report_first_and_never_as_certain()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(ExpenseReportCsv, "expenses.csv");
        var kinds = (await host.GetAsync($"/api/papers/{paper}/preview?rows=5")).GetProperty("suggestions").EnumerateArray()
            .Select(s => (Kind: s.GetProperty("kindId").GetString(), Score: s.GetProperty("score").GetInt32())).ToList();
        Assert.Equal("expense-report", kinds[0].Kind);
        Assert.True(kinds[0].Score > kinds.Single(k => k.Kind == "receipt").Score);
        Assert.All(kinds, k => Assert.True(k.Score < 100));
    }

    [Theory]
    [InlineData("Office shop", true)]
    [InlineData("Corner Store #12", true)]
    [InlineData("Fake Supply Co", true)]
    [InlineData("Example Cleaning Services", true)]
    [InlineData("Pat Example", false)]
    [InlineData("Store manager Pat Example", false)]
    [InlineData("Dana Shopman", false)]
    public void A_closing_business_word_marks_a_business_and_a_person_stays_a_person(string name, bool business)
        => Assert.Equal(business, Application.Vendors.VendorNamePrivacy.IsCompany(name));

    // Regression: W7 QA P0 and P2, found by blind QA on 2026-12-26. Report: .scratch/w7/qa/report.md

    /// <summary>The same charge from an expense and from the card statement reaches the books once, whichever posts first.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task One_card_charge_reaches_the_books_once_in_either_order(bool statementFirst, bool restartBetween)
    {
        Guid supplies, card, expenseId, rowId = Guid.Empty;
        await using (var first = await TestHost.OpenAsync(_root))
        {
            supplies = await AccountByCodeAsync(first, "5800");
            card = await AccountByCodeAsync(first, "2300");
            expenseId = await AddCardExpenseAsync(first);
            await first.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
            if (statementFirst) rowId = await StageCardLineAsync(first, card);
            if (statementFirst) await first.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies });
            else await first.PostAsync($"/api/expenses/{expenseId}/post", new { });
            if (!restartBetween) await PostTheOtherSideAsync(first);
        }

        if (!restartBetween) return;
        await using var again = await TestHost.OpenFreshAsync(_root);
        await again.PostAsync("/api/vault/unlock", new { passphrase = "fake passphrase for tests" });
        await PostTheOtherSideAsync(again);

        async Task PostTheOtherSideAsync(TestHost host)
        {
            if (statementFirst)
            {
                var listed = (await host.GetAsync("/api/expenses")).EnumerateArray().Single();
                await host.PostResponseAsync($"/api/expenses/{expenseId}/post", new { });
                Assert.Equal(-75m, await CardTotalAsync(host, card));
                Assert.Equal("matched", listed.GetProperty("status").GetString());
            }
            else
            {
                var late = await StageCardLineAsync(host, card);
                var refused = await host.PostResponseAsync($"/api/imports/rows/{late}/post", new { categoryAccountId = supplies });
                Assert.Equal(-75m, await CardTotalAsync(host, card));
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            }
        }
    }

    /// <summary>Two equal charges on the same day are two charges: one card line answers for one expense only.</summary>
    [Fact]
    public async Task One_posted_card_line_answers_for_one_of_two_equal_expenses()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var one = await AddCardExpenseAsync(host);
        await host.WithServicesAsync(async services =>
        {
            var store = services.GetRequiredService<IExpenseStore>();
            await store.AddAsync(Domain.Entities.ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Office shop", 75m, "More paper",
                Domain.Enums.PaidWith.BusinessCard, false, null, DateTime.UtcNow));
            await store.SaveChangesAsync();
            return 0;
        });
        var ids = (await host.GetAsync("/api/expenses")).EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(one, ids);
        foreach (var id in ids)
            await host.PutAsync($"/api/expenses/{id}", new { categoryAccountId = supplies, creditAccountId = card });
        var rowId = await StageCardLineAsync(host, card);
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies });
        foreach (var id in ids) await host.PostAsync($"/api/expenses/{id}/post", new { });
        Assert.Equal(-150m, await CardTotalAsync(host, card));
    }

    /// <summary>A reversed statement entry holds no money, so the expense must still be able to post.</summary>
    [Fact]
    public async Task An_expense_still_posts_when_the_matching_statement_entry_was_reversed()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
        var rowId = await StageCardLineAsync(host, card);
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies });
        var entryId = await host.WithServicesAsync(async services =>
            (await services.GetRequiredService<ILedgerStore>().GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue)).First().EntryId);
        await host.PostAsync($"/api/ledger/entries/{entryId}/reverse", new { reversalDate = "2026-01-09", memo = "Fake mistake" });

        var posted = await host.PostAsync($"/api/expenses/{expenseId}/post", new { });
        Assert.True(posted.GetProperty("posted").GetBoolean());
        Assert.Equal(-75m, await CardTotalAsync(host, card));
    }

    /// <summary>The card account can be picked before the category, and the pick is kept.</summary>
    [Fact]
    public async Task The_card_account_can_be_picked_before_the_category()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);
        var picked = await host.PutResponseAsync($"/api/expenses/{expenseId}", new { creditAccountId = card });
        Assert.Equal(HttpStatusCode.OK, picked.StatusCode);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = await AccountByCodeAsync(host, "5800") });
        var listed = (await host.GetAsync("/api/expenses")).EnumerateArray().Single();
        Assert.Equal(card, listed.GetProperty("creditAccountId").GetGuid());
    }

    // Regression: BG-300, found by blind QA on 2026-12-26.

    /// <summary>Discarding an import lets go of the expense that was waiting for its line, and the charge can still reach the books once.</summary>
    [Fact]
    public async Task Discarding_an_import_releases_the_expense_matched_to_its_line()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);
        var batch = await host.AddStatementAsync(await host.UploadAsync(CardStatementCsv, "card-jan.csv"), card);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
        Assert.Equal("matched", (await ExpenseAsync(host)).GetProperty("status").GetString());

        await host.PostAsync($"/api/imports/{batch}/discard", new { });

        var freed = await ExpenseAsync(host);
        Assert.Equal("needsPaidWith", freed.GetProperty("status").GetString());
        Assert.Equal(supplies, freed.GetProperty("categoryAccountId").GetGuid());
        await host.PutAsync($"/api/expenses/{expenseId}", new { paidWith = "businessCard", creditAccountId = card });
        Assert.True((await host.PostAsync($"/api/expenses/{expenseId}/post", new { })).GetProperty("posted").GetBoolean());
        Assert.Equal(-75m, await CardTotalAsync(host, card));
    }

    /// <summary>Books that already hold a stuck expense from v1.1.3 heal: the line is gone, so the match is gone.</summary>
    [Fact]
    public async Task An_expense_left_matched_to_a_discarded_line_by_an_older_version_can_be_posted()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);
        await StageCardLineAsync(host, card);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });
        await host.WithServicesAsync(async services =>
        {
            var db = services.GetRequiredService<OfflineCPADbContext>();
            db.StagedRows.Single().Discard();
            return await db.SaveChangesAsync();
        });

        Assert.Equal("needsPaidWith", (await ExpenseAsync(host)).GetProperty("status").GetString());
        await host.PutAsync($"/api/expenses/{expenseId}", new { paidWith = "businessCard", creditAccountId = card });
        Assert.True((await host.PostAsync($"/api/expenses/{expenseId}/post", new { })).GetProperty("posted").GetBoolean());
        Assert.Equal(-75m, await CardTotalAsync(host, card));
    }

    /// <summary>An imported line is not in the books until it posts, and the expense must say so.</summary>
    [Fact]
    public async Task An_expense_waits_for_its_card_line_until_that_line_posts()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var expenseId = await AddCardExpenseAsync(host);
        var rowId = await StageCardLineAsync(host, card);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies, creditAccountId = card });

        Assert.True((await ExpenseAsync(host)).GetProperty("waitingForCardLine").GetBoolean());
        var note = (await host.PostAsync($"/api/expenses/{expenseId}/post", new { })).GetProperty("note").GetString()!;
        Assert.DoesNotContain("already in your books", note, StringComparison.Ordinal);

        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies });
        Assert.False((await ExpenseAsync(host)).GetProperty("waitingForCardLine").GetBoolean());
        Assert.Equal(-75m, await CardTotalAsync(host, card));
    }

    // Regression: found by blind QA (case D) on 2026-12-26.

    /// <summary>
    /// The card line is posted, then a second statement repeats it. The repeat never needs posting, so an
    /// expense for that charge is covered already, and throwing the repeat away must not undo that.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_posted_card_line_covers_the_expense_even_when_a_later_import_repeats_it(bool askPostFirst)
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var rowId = await StageCardLineAsync(host, card);
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies });
        var repeat = await host.AddStatementAsync(await host.UploadAsync(
            CardStatementCsv + "\n01/20/2026,Print shop,-12.00\n", "card-jan-longer.csv"), card);
        var expenseId = await AddCardExpenseAsync(host);
        await host.PutAsync($"/api/expenses/{expenseId}", new { categoryAccountId = supplies });

        Assert.False((await ExpenseAsync(host)).GetProperty("waitingForCardLine").GetBoolean());
        if (askPostFirst)
        {
            var note = (await host.PostAsync($"/api/expenses/{expenseId}/post", new { })).GetProperty("note").GetString()!;
            Assert.Contains("already in your books", note, StringComparison.Ordinal);
        }

        await host.PostAsync($"/api/imports/{repeat}/discard", new { });

        Assert.Equal("matched", (await ExpenseAsync(host)).GetProperty("status").GetString());
        Assert.False((await host.PostAsync($"/api/expenses/{expenseId}/post", new { })).GetProperty("posted").GetBoolean());
        Assert.Equal(-75m, await CardTotalAsync(host, card));
    }

    /// <summary>A reversed line covers nothing, so an expense on its repeat keeps waiting for the repeat.</summary>
    [Fact]
    public async Task A_reversed_card_line_does_not_cover_an_expense_matched_to_its_repeat()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var supplies = await AccountByCodeAsync(host, "5800");
        var card = await AccountByCodeAsync(host, "2300");
        var rowId = await StageCardLineAsync(host, card);
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies });
        await host.AddStatementAsync(await host.UploadAsync(
            CardStatementCsv + "\n01/20/2026,Print shop,-12.00\n", "card-jan-longer.csv"), card);
        var entryId = await host.WithServicesAsync(async services =>
            (await services.GetRequiredService<ILedgerStore>().GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue)).First().EntryId);
        await host.PostAsync($"/api/ledger/entries/{entryId}/reverse", new { reversalDate = "2026-01-09", memo = "Fake mistake" });
        await AddCardExpenseAsync(host);

        Assert.True((await ExpenseAsync(host)).GetProperty("waitingForCardLine").GetBoolean());
    }

    private static async Task<System.Text.Json.JsonElement> ExpenseAsync(TestHost host)
        => (await host.GetAsync("/api/expenses")).EnumerateArray().Single();

    private static async Task<Guid> StageCardLineAsync(TestHost host, Guid card)
    {
        var batch = await host.AddStatementAsync(await host.UploadAsync(CardStatementCsv, "card-jan.csv"), card);
        return (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single().GetProperty("row").GetProperty("id").GetGuid();
    }

    private static Task<decimal> CardTotalAsync(TestHost host, Guid card) => host.WithServicesAsync(async services =>
        (await services.GetRequiredService<ILedgerStore>().GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue))
            .Where(l => l.AccountId == card).Sum(l => l.Amount));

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
