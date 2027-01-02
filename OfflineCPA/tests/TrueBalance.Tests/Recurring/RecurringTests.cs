using System.Net;
using System.Text.Json;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Recurring;

/// <summary>TD-094: repeating entries and ordered category rules through the real HTTP host and EF store.</summary>
public sealed class RecurringTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-recurring", Guid.NewGuid().ToString("N"));

    public RecurringTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<TestHost> OpenAsync(string kind = "sole-proprietor")
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        return host;
    }

    private static async Task<Guid> AccountAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    private static async Task<decimal> BalanceAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty("balance").GetDecimal();

    private static async Task<Guid> StatementRowAsync(TestHost host, Guid bank, DateOnly date, string desc, decimal amount)
    {
        var csv = $"Date,Description,Amount\n{date:yyyy-MM-dd},{desc},{amount:0.00}\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, bank);
        return (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
    }

    [Fact]
    public void Anchor_due_dates_and_period_keys_clamp_month_end_and_leap_years()
    {
        var monthly = new RecurringEntry
        {
            Frequency = RecurringFrequency.Monthly,
            AnchorDate = new DateOnly(2026, 1, 31)
        };
        Assert.Equal(new DateOnly(2026, 1, 31), monthly.DueDateAt(0));
        Assert.Equal(new DateOnly(2026, 2, 28), monthly.DueDateAt(1));
        Assert.Equal(new DateOnly(2026, 3, 31), monthly.DueDateAt(2));
        Assert.Equal(new DateOnly(2026, 4, 30), monthly.DueDateAt(3));
        Assert.Equal("2026-01", monthly.PeriodKeyFor(monthly.DueDateAt(0)));
        Assert.Equal("2026-02", monthly.PeriodKeyFor(monthly.DueDateAt(1)));
        Assert.Equal("2026-03", monthly.PeriodKeyFor(monthly.DueDateAt(2)));

        var yearly = new RecurringEntry
        {
            Frequency = RecurringFrequency.Yearly,
            AnchorDate = new DateOnly(2024, 2, 29)
        };
        Assert.Equal(new DateOnly(2024, 2, 29), yearly.DueDateAt(0));
        Assert.Equal(new DateOnly(2025, 2, 28), yearly.DueDateAt(1));
        Assert.Equal(new DateOnly(2028, 2, 29), yearly.DueDateAt(4));
        Assert.Equal("2025", yearly.PeriodKeyFor(yearly.DueDateAt(1)));

        var weekly = new RecurringEntry
        {
            Frequency = RecurringFrequency.Weekly,
            AnchorDate = new DateOnly(2025, 12, 29)
        };
        Assert.Equal("2026-W01", weekly.PeriodKeyFor(weekly.DueDateAt(0)));
        Assert.Equal("2026-W05", RecurringEntry.PeriodKeyFor(RecurringFrequency.Weekly, new DateOnly(2026, 1, 26)));
    }

    [Fact]
    public async Task Post_once_second_post_409_and_store_unique_index_blocks_duplicate()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var rent = await AccountAsync(host, "5700");
        // The app's "today" is the local date (BG-390), so the test uses the same date.
        var today = DateOnly.FromDateTime(DateTime.Now);
        var firstDate = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);

        var created = await host.PostAsync("/api/recurring", new
        {
            payee = "Example Landlord",
            moneyIn = false,
            amount = 1200m,
            categoryAccountId = rent,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate
        });
        var id = created.GetProperty("id").GetGuid();
        var periodKey = $"{firstDate:yyyy-MM}";

        // Post first period (with date in next month to prove PeriodKey still locks the due period).
        var posted = await host.PostAsync($"/api/recurring/{id}/post", new
        {
            periodKey,
            date = firstDate.AddDays(3),
            amount = 1200m,
            moneyAccountId = checking,
            categoryAccountId = rent,
            purpose = "Office rent",
            vendorId = (Guid?)null,
            entry = new { mode = "new" }
        });
        Assert.NotEqual(Guid.Empty, posted.GetProperty("entryId").GetGuid());
        Assert.Equal(1, await EntryCountAsync(host));
        Assert.Equal(1200m, await BalanceAsync(host, "5700"));
        Assert.Equal(-1200m, await BalanceAsync(host, "1000"));

        // Second post of the same period -> 409 Conflict, writes nothing.
        var dup = await host.PostResponseAsync($"/api/recurring/{id}/post", new
        {
            periodKey,
            date = firstDate.AddDays(4),
            amount = 1200m,
            moneyAccountId = checking,
            categoryAccountId = rent,
            purpose = "Office rent",
            vendorId = (Guid?)null,
            entry = new { mode = "new" }
        });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
        Assert.Equal(1, await EntryCountAsync(host));

        // Store-level unique insert fails on (RecurringEntryId, PeriodKey).
        await host.WithServicesAsync(async sp =>
        {
            var db = sp.GetRequiredService<OfflineCPADbContext>();
            db.RecurringOccurrences.Add(new RecurringOccurrence
            {
                Id = Guid.NewGuid(),
                RecurringEntryId = id,
                PeriodKey = periodKey,
                DueDate = firstDate,
                State = RecurringOccurrence.StatePosted,
                CreatedUtc = DateTime.UtcNow
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            return 0;
        });
    }

    [Fact]
    public async Task Past_due_oldest_first_reanchor_and_locked_year_refusal()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var rent = await AccountAsync(host, "5700");

        // Close 2025 before trying to post into 2025.
        await host.PostAsync("/api/ledger/years/2025/close", new { });

        var jan31 = new DateOnly(2025, 1, 31);
        var created = await host.PostAsync("/api/recurring", new
        {
            payee = "Example Landlord",
            moneyIn = false,
            amount = 1200m,
            categoryAccountId = rent,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = jan31
        });
        var id = created.GetProperty("id").GetGuid();

        var overview = await host.GetAsync("/api/recurring");
        var dueDates = overview.GetProperty("due").EnumerateArray()
            .Select(d => d.GetProperty("dueDate").GetString()).ToList();
        Assert.Equal("2025-01-31", dueDates[0]);
        Assert.Equal("2025-02-28", dueDates[1]);
        Assert.Equal("2025-03-31", dueDates[2]);
        Assert.Equal("2025-04-30", dueDates[3]);

        // Locked year refuses with expected message and writes nothing.
        var lockedResp = await host.PostResponseAsync($"/api/recurring/{id}/post", new
        {
            periodKey = "2025-01",
            date = "2025-01-31",
            amount = 1200m,
            moneyAccountId = checking,
            categoryAccountId = rent,
            purpose = "Office rent",
            vendorId = (Guid?)null,
            entry = new { mode = "new" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, lockedResp.StatusCode);
        Assert.Contains("2025 is locked. Pick a date in an open year.", await TestHost.BodyAsync(lockedResp));
        Assert.Equal(0, await EntryCountAsync(host));

        // Re-anchor NextDate to an open year and verify NextDate updates.
        var updated = await host.PutAsync($"/api/recurring/{id}", new
        {
            payee = "Example Landlord",
            moneyIn = false,
            amount = 1250m,
            categoryAccountId = rent,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = "2026-01-15"
        });
        Assert.Equal("2026-01-15", updated.GetProperty("nextDate").GetString());
    }

    [Fact]
    public async Task Post_then_import_equals_one_entry_and_import_then_link_equals_one_entry()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var rent = await AccountAsync(host, "5700");
        // The app's "today" is the local date (BG-390), so the test uses the same date.
        var today = DateOnly.FromDateTime(DateTime.Now);
        var d1 = today.AddDays(-10);

        // 1. Post recurring first, then import statement line -> bookedEntryId matches, single entry.
        var r1 = (await host.PostAsync("/api/recurring", new
        {
            payee = "Example Landlord",
            moneyIn = false,
            amount = 1200m,
            categoryAccountId = rent,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = d1
        })).GetProperty("id").GetGuid();

        var p1 = await host.PostAsync($"/api/recurring/{r1}/post", new
        {
            periodKey = $"{d1:yyyy-MM}",
            date = d1,
            amount = 1200m,
            moneyAccountId = checking,
            categoryAccountId = rent,
            purpose = "Monthly rent",
            vendorId = (Guid?)null,
            entry = new { mode = "new" }
        });
        var entry1 = p1.GetProperty("entryId").GetGuid();

        var paper1 = await host.UploadAsync($"Date,Description,Amount\n{d1.AddDays(1):yyyy-MM-dd},Example Landlord,-1200.00\n", "s1.csv");
        var batch1 = await host.AddStatementAsync(paper1, checking);
        var row1 = (await host.GetAsync($"/api/imports/{batch1}/rows")).EnumerateArray().Single();
        Assert.Equal(entry1, row1.GetProperty("bookedEntryId").GetGuid());
        Assert.Equal(1, await EntryCountAsync(host));

        // 2. Import and post statement line first, then link recurring -> candidates shows it, link creates no new entry.
        var d2 = today.AddDays(-4);
        var importedRowId = await StatementRowAsync(host, checking, d2, "Example Software", -29m);
        var software = await AccountAsync(host, "5600");
        var importedEntry = (await host.PostAsync($"/api/imports/rows/{importedRowId}/post", new
        {
            categoryAccountId = software,
            reviewed = true
        })).GetProperty("id").GetGuid();

        var r2 = (await host.PostAsync("/api/recurring", new
        {
            payee = "Example Software",
            moneyIn = false,
            amount = 29m,
            categoryAccountId = software,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = d2.AddDays(-1)
        })).GetProperty("id").GetGuid();

        var overview = await host.GetAsync("/api/recurring");
        var due2 = overview.GetProperty("due").EnumerateArray().Single(d => d.GetProperty("id").GetGuid() == r2);
        var candidate = Assert.Single(due2.GetProperty("candidates").EnumerateArray());
        Assert.Equal(importedEntry, candidate.GetProperty("entryId").GetGuid());

        var linked = await host.PostAsync($"/api/recurring/{r2}/post", new
        {
            periodKey = $"{d2.AddDays(-1):yyyy-MM}",
            date = d2,
            amount = 29m,
            moneyAccountId = checking,
            categoryAccountId = software,
            purpose = "Software subscription",
            vendorId = (Guid?)null,
            entry = new { mode = "existing", entryId = importedEntry }
        });
        Assert.Equal(importedEntry, linked.GetProperty("entryId").GetGuid());
        Assert.Equal(2, await EntryCountAsync(host));

        // Removing a linked occurrence untags only: the imported entry stays unreversed and the period reopens.
        var linkedOccId = linked.GetProperty("occurrenceId").GetGuid();
        var untagResp = await host.DeleteResponseAsync($"/api/recurring/occurrences/{linkedOccId}");
        Assert.Equal(HttpStatusCode.OK, untagResp.StatusCode);
        Assert.Equal(2, await EntryCountAsync(host)); // no reversal entry added
        var afterUntag = await host.GetAsync("/api/recurring");
        Assert.Contains(afterUntag.GetProperty("due").EnumerateArray(),
            d => d.GetProperty("id").GetGuid() == r2);
    }

    [Fact]
    public async Task Skip_undo_change_remove_stop_and_register_reversal()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var rent = await AccountAsync(host, "5700");
        // The app's "today" is the local date (BG-390), so the test uses the same date.
        var today = DateOnly.FromDateTime(DateTime.Now);
        var d1 = today.AddDays(-40);

        var id = (await host.PostAsync("/api/recurring", new
        {
            payee = "Example Landlord",
            moneyIn = false,
            amount = 1000m,
            categoryAccountId = rent,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = d1
        })).GetProperty("id").GetGuid();
        var p1Key = $"{d1:yyyy-MM}";

        // Skip and undo.
        var skipped = await host.PostAsync($"/api/recurring/{id}/skip", new { periodKey = p1Key });
        var skipOccId = skipped.GetProperty("occurrenceId").GetGuid();
        var afterSkip = await host.GetAsync("/api/recurring");
        Assert.Single(afterSkip.GetProperty("skipped").EnumerateArray());
        Assert.DoesNotContain(afterSkip.GetProperty("due").EnumerateArray(),
            d => d.GetProperty("id").GetGuid() == id && d.GetProperty("periodKey").GetString() == p1Key);

        var undo = await host.DeleteResponseAsync($"/api/recurring/occurrences/{skipOccId}");
        Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
        var afterUndo = await host.GetAsync("/api/recurring");
        Assert.Empty(afterUndo.GetProperty("skipped").EnumerateArray());
        Assert.Contains(afterUndo.GetProperty("due").EnumerateArray(),
            d => d.GetProperty("id").GetGuid() == id && d.GetProperty("periodKey").GetString() == p1Key);

        // Post p1, then change amount via PUT occurrence (reverses old once, posts one new).
        var post1 = await host.PostAsync($"/api/recurring/{id}/post", new
        {
            periodKey = p1Key,
            date = d1,
            amount = 1000m,
            moneyAccountId = checking,
            categoryAccountId = rent,
            purpose = "Rent",
            vendorId = (Guid?)null,
            entry = new { mode = "new" }
        });
        var occ1Id = post1.GetProperty("occurrenceId").GetGuid();
        var entry1 = post1.GetProperty("entryId").GetGuid();

        var changed = await host.PutAsync($"/api/recurring/occurrences/{occ1Id}", new
        {
            date = d1,
            amount = 1100m,
            moneyAccountId = checking,
            categoryAccountId = rent,
            purpose = "Updated rent",
            vendorId = (Guid?)null
        });
        var entry2 = changed.GetProperty("entryId").GetGuid();
        Assert.NotEqual(entry1, entry2);
        Assert.Equal(1100m, await BalanceAsync(host, "5700"));
        Assert.Equal(3, await EntryCountAsync(host)); // original + reversal + new

        // Delete occurrence reverses once and frees the period.
        var removed = await host.DeleteResponseAsync($"/api/recurring/occurrences/{occ1Id}");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(0m, await BalanceAsync(host, "5700"));
        var afterRemove = await host.GetAsync("/api/recurring");
        Assert.Contains(afterRemove.GetProperty("due").EnumerateArray(),
            d => d.GetProperty("id").GetGuid() == id && d.GetProperty("periodKey").GetString() == p1Key);

        // Post again, then reverse directly on the register -> period stays closed (no silent re-due).
        var postAgain = await host.PostAsync($"/api/recurring/{id}/post", new
        {
            periodKey = p1Key,
            date = d1,
            amount = 1100m,
            moneyAccountId = checking,
            categoryAccountId = rent,
            purpose = "Rent",
            vendorId = (Guid?)null,
            entry = new { mode = "new" }
        });
        var entry3 = postAgain.GetProperty("entryId").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{entry3}/reverse", new { reversalDate = d1, memo = "Wrong month" });

        var afterRegisterReverse = await host.GetAsync("/api/recurring");
        Assert.DoesNotContain(afterRegisterReverse.GetProperty("due").EnumerateArray(),
            d => d.GetProperty("id").GetGuid() == id && d.GetProperty("periodKey").GetString() == p1Key);
        Assert.Contains(afterRegisterReverse.GetProperty("recent").EnumerateArray(),
            r => r.GetProperty("entryId").GetGuid() == entry3 && r.GetProperty("reversed").GetBoolean());

        // Stop repeating hides entry from due and entries while recent stays.
        await host.PostAsync($"/api/recurring/{id}/stop", new { });
        var afterStop = await host.GetAsync("/api/recurring");
        Assert.Empty(afterStop.GetProperty("due").EnumerateArray());
        Assert.Empty(afterStop.GetProperty("entries").EnumerateArray());
        Assert.NotEmpty(afterStop.GetProperty("recent").EnumerateArray());
    }

    [Fact]
    public async Task Household_books_need_no_purpose_and_money_in_posts_debit_bank_credit_revenue()
    {
        await using var host = await OpenAsync("household");
        var checking = await AccountAsync(host, "1000");
        var card = await AccountAsync(host, "2000"); // Liability with Kind == null
        var housing = await AccountAsync(host, "5000");
        var salary = await AccountAsync(host, "4000");
        // The app's "today" is the local date (BG-390), so the test uses the same date.
        var today = DateOnly.FromDateTime(DateTime.Now);

        var outEntry = await host.PostAsync("/api/recurring", new
        {
            payee = "Example Utility",
            moneyIn = false,
            amount = 90m,
            categoryAccountId = housing,
            moneyAccountId = card,
            frequency = "monthly",
            firstDate = today
        });
        var outId = outEntry.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/recurring/{outId}/post", new
        {
            periodKey = $"{today:yyyy-MM}",
            date = today,
            amount = 90m,
            moneyAccountId = card,
            categoryAccountId = housing,
            entry = new { mode = "new" }
        });
        Assert.Equal(90m, await BalanceAsync(host, "5000"));
        Assert.Equal(-90m, await BalanceAsync(host, "2000"));

        var inEntry = await host.PostAsync("/api/recurring", new
        {
            payee = "Example Employer",
            moneyIn = true,
            amount = 2000m,
            categoryAccountId = salary,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = today
        });
        var inId = inEntry.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/recurring/{inId}/post", new
        {
            periodKey = $"{today:yyyy-MM}",
            date = today,
            amount = 2000m,
            moneyAccountId = checking,
            categoryAccountId = salary,
            entry = new { mode = "new" }
        });
        Assert.Equal(2000m, await BalanceAsync(host, "1000"));
        Assert.Equal(-2000m, await BalanceAsync(host, "4000"));
    }

    [Fact]
    public async Task Business_money_out_requires_purpose_links_1099_vendor_and_warns_on_unposted_expense()
    {
        await using var host = await OpenAsync("sole-proprietor");
        var checking = await AccountAsync(host, "1000");
        var contractLabor = await AccountAsync(host, "5300");
        // The app's "today" is the local date (BG-390), so the test uses the same date.
        var today = DateOnly.FromDateTime(DateTime.Now);

        var vendorId = (await host.PostAsync("/api/vendors", new
        {
            name = "Example Contractor LLC",
            issue1099 = true
        })).GetProperty("id").GetGuid();

        // Add an unposted expense matching payee/amount/date to test warning.
        var paper = await host.UploadAsync(
            $"Date,Paid To,Amount,Purpose,Paid With\n{today:MM/dd/yyyy},Example Contractor LLC,750.00,Consulting,Debit\n",
            "exp.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "expense-report" });
        var fieldMap = new[] { "date", "paidTo", "amount", "purpose", "paidWith" }
            .Select((name, column) => (name, column)).ToDictionary(f => f.name, f => (object?)new { f.column });
        await host.PostAsync($"/api/papers/{paper}/template",
            new { templateId = (Guid?)null, name = "Exp", fieldMap, options = (object?)null });
        await host.PostAsync($"/api/papers/{paper}/add", new { });

        var recId = (await host.PostAsync("/api/recurring", new
        {
            payee = "Example Contractor LLC",
            moneyIn = false,
            amount = 750m,
            categoryAccountId = contractLabor,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = today
        })).GetProperty("id").GetGuid();

        var overview = await host.GetAsync("/api/recurring");
        var dueItem = Assert.Single(overview.GetProperty("due").EnumerateArray());
        Assert.Contains("unposted expense", dueItem.GetProperty("unpostedExpenseWarning").GetString(), StringComparison.OrdinalIgnoreCase);

        var missingPurpose = await host.PostResponseAsync($"/api/recurring/{recId}/post", new
        {
            periodKey = $"{today:yyyy-MM}",
            date = today,
            amount = 750m,
            moneyAccountId = checking,
            categoryAccountId = contractLabor,
            purpose = "",
            vendorId,
            entry = new { mode = "new" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingPurpose.StatusCode);

        await host.PostAsync($"/api/recurring/{recId}/post", new
        {
            periodKey = $"{today:yyyy-MM}",
            date = today,
            amount = 750m,
            moneyAccountId = checking,
            categoryAccountId = contractLabor,
            purpose = "Monthly retainer",
            vendorId,
            entry = new { mode = "new" }
        });

        var summary = await host.GetAsync($"/api/vendors/1099?year={today.Year}");
        var vendorRow = Assert.Single(summary.GetProperty("vendors").EnumerateArray());
        Assert.Equal(750m, vendorRow.GetProperty("countedTotal").GetDecimal());
    }

    [Fact]
    public async Task Category_rules_respect_sort_order_user_over_learned_and_plug_into_import_flow()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var supplies = await AccountAsync(host, "5800");
        var office = await AccountAsync(host, "5600");
        var utilities = await AccountAsync(host, "6100");
        // The app's "today" is the local date (BG-390), so the test uses the same date.
        var today = DateOnly.FromDateTime(DateTime.Now);

        // 1. Post a staged row with no user rule -> upserts a learned rule.
        var row1 = await StatementRowAsync(host, checking, today.AddDays(-5), "Example Utility Co", -85m);
        await host.PostAsync($"/api/imports/rows/{row1}/post", new { categoryAccountId = utilities, reviewed = true });

        var rulesAfterLearn = (await host.GetAsync("/api/category-rules")).EnumerateArray().ToList();
        var learnedRule = Assert.Single(rulesAfterLearn);
        Assert.True(learnedRule.GetProperty("learned").GetBoolean());
        Assert.Equal(utilities, learnedRule.GetProperty("categoryAccountId").GetGuid());

        // New batch with same payee gets suggestion from learned rule.
        var row2 = await StatementRowAsync(host, checking, today.AddDays(-3), "Example Utility Co", -92m);
        var batch2 = (await host.GetAsync("/api/imports")).EnumerateArray().First().GetProperty("id").GetGuid();
        var reviewRow2 = (await host.GetAsync($"/api/imports/{batch2}/rows")).EnumerateArray().Single();
        Assert.Equal(utilities, reviewRow2.GetProperty("suggestedCategoryAccountId").GetGuid());

        // 2. Add a user rule matching the same payee with Office Expense -> user rule beats learned rule!
        var userRule = await host.PostAsync("/api/category-rules", new
        {
            payeeContains = "Example Utility",
            moneyIn = false,
            categoryAccountId = office,
            moneyAccountId = checking
        });
        var userRuleId = userRule.GetProperty("id").GetGuid();

        var suggest = await host.GetAsync("/api/category-rules/suggest?payee=Example%20Utility%20Co&moneyIn=false");
        Assert.Equal(office, suggest.GetProperty("categoryAccountId").GetGuid());
        Assert.Equal(userRuleId, suggest.GetProperty("ruleId").GetGuid());

        // Posting row2 when a user rule matches must NOT overwrite/create a learned rule for that payee.
        await host.PostAsync($"/api/imports/rows/{row2}/post", new { categoryAccountId = supplies, reviewed = true });
        var afterUserMatchPost = (await host.GetAsync("/api/category-rules")).EnumerateArray().ToList();
        Assert.Equal(utilities, afterUserMatchPost.Single(r => r.GetProperty("learned").GetBoolean())
            .GetProperty("categoryAccountId").GetGuid());

        // 3. Add a second user rule and test Move up / Move down order.
        var secondUserRule = await host.PostAsync("/api/category-rules", new
        {
            payeeContains = "Utility Co",
            moneyIn = false,
            categoryAccountId = supplies,
            moneyAccountId = checking
        });
        var secondId = secondUserRule.GetProperty("id").GetGuid();

        // Currently userRuleId is first -> office wins.
        var beforeMove = await host.GetAsync("/api/category-rules/suggest?payee=Example%20Utility%20Co&moneyIn=false");
        Assert.Equal(office, beforeMove.GetProperty("categoryAccountId").GetGuid());

        // Move secondId up -> supplies wins.
        await host.PostAsync($"/api/category-rules/{secondId}/move", new { up = true });
        var afterMove = await host.GetAsync("/api/category-rules/suggest?payee=Example%20Utility%20Co&moneyIn=false");
        Assert.Equal(supplies, afterMove.GetProperty("categoryAccountId").GetGuid());

        // Delete secondId -> back to userRuleId (office).
        var del = await host.DeleteResponseAsync($"/api/category-rules/{secondId}");
        Assert.Equal(HttpStatusCode.OK, del.StatusCode);
        var afterDelete = await host.GetAsync("/api/category-rules/suggest?payee=Example%20Utility%20Co&moneyIn=false");
        Assert.Equal(office, afterDelete.GetProperty("categoryAccountId").GetGuid());

        // Null suggestion when nothing matches.
        var none = await host.GetAsync("/api/category-rules/suggest?payee=Unmatched%20Vendor&moneyIn=false");
        Assert.Equal(JsonValueKind.Null, none.ValueKind);
    }

    [Fact]
    public async Task Payee_and_rule_text_are_masked_before_saving()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var utilities = await AccountAsync(host, "6100");
        // The app's "today" is the local date (BG-390), so the test uses the same date.
        var today = DateOnly.FromDateTime(DateTime.Now);

        var createdRec = await host.PostAsync("/api/recurring", new
        {
            payee = "Account 1234567890",
            moneyIn = false,
            amount = 50m,
            categoryAccountId = utilities,
            moneyAccountId = checking,
            frequency = "monthly",
            firstDate = today
        });
        Assert.DoesNotContain("1234567890", createdRec.GetProperty("payee").GetString());

        var createdRule = await host.PostAsync("/api/category-rules", new
        {
            payeeContains = "Account 1234567890",
            moneyIn = false,
            categoryAccountId = utilities,
            moneyAccountId = checking
        });
        Assert.DoesNotContain("1234567890", createdRule.GetProperty("payeeContains").GetString());
    }
}
