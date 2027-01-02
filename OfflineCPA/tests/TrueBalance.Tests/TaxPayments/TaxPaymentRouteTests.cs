using System.Net;
using System.Text.Json;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.TaxPayments;

/// <summary>TD-038: estimated tax payments through the real HTTP host and EF store, on sole proprietor, S corporation and household books.</summary>
public sealed class TaxPaymentRouteTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 6, 15);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-tax-payments", Guid.NewGuid().ToString("N"));

    public TaxPaymentRouteTests() => Directory.CreateDirectory(_root);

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

    /// <summary>Absolute balance, so the test checks the amount and not the sign convention of each account type.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
        => Math.Abs((await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty("balance").GetDecimal());

    private static object Pay(string who, decimal amount, bool federal = true, string? state = null, string type = "estimated",
        int? quarter = 1, Guid? paidFrom = null, Guid? company = null, Guid? shareholder = null, object? entry = null,
        Guid? paper = null, DateOnly? on = null, Guid[]? differentFrom = null)
        => new
        {
            taxYear = Day.Year, who, shareholderId = shareholder, federal, stateName = state, type, quarter,
            datePaid = on ?? Day, amount, confirmation = (string?)null, paidFromAccountId = paidFrom,
            companyAccountId = company, paperId = paper, entry, differentFromLineIds = differentFrom
        };

    /// <summary>The refusal must carry the code and the line that matched; the plain sentence is only for people.</summary>
    private static async Task<Guid> AssertPossibleDuplicateAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("possible_duplicate", body.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("error").GetString()));
        return body.RootElement.GetProperty("matchedLineId").GetGuid();
    }

    /// <summary>A hand-posted entry on the bank account, against Rent, dated like the payment.</summary>
    private static async Task<Guid> HandPostAsync(TestHost host, Guid bank, decimal bankAmount)
    {
        var rent = await AccountAsync(host, "5700");
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = Day.ToString("yyyy-MM-dd"), memo = "Bank payment",
            lines = new[] { new { accountId = bank, amount = bankAmount }, new { accountId = rent, amount = -bankAmount } },
        });
        var id = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{id}/post");
        return id;
    }

    private static Task<List<TaxPayment>> SavedPaymentsAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().TaxPayments.ToListAsync());

    private static Task<StagedRow> StagedRowAsync(TestHost host, Guid id)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows.SingleAsync(r => r.Id == id));

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    private static async Task<Guid> ImportRowAsync(TestHost host, Guid bank, string description, decimal amount)
    {
        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},{description},{amount:0.00}\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, bank);
        return (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
    }

    private static async Task<Guid> PostImportedAsync(TestHost host, Guid rowId, Guid categoryAccountId)
        => (await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId, reviewed = true }))
            .GetProperty("id").GetGuid();

    [Fact]
    public async Task Sole_proprietor_estimated_payment_posts_owner_draw_once()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");

        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));

        Assert.Equal("posted", saved.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));
        Assert.Equal(500m, await BalanceAsync(host, "3200"));
        Assert.Equal(500m, await BalanceAsync(host, "1000"));
        var overview = await host.GetAsync("/api/tax-payments?taxYear=2026");
        Assert.Equal(500m, overview.GetProperty("federalTotal").GetDecimal());
        Assert.Equal(500m, overview.GetProperty("quarters").EnumerateArray().First().GetProperty("federal").GetDecimal());
    }

    [Fact]
    public async Task Overpayment_and_personal_account_payments_post_nothing()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");

        var overpaid = await host.PostAsync("/api/tax-payments", Pay("you", 300m, type: "overpayment", paidFrom: checking));
        var personal = await host.PostAsync("/api/tax-payments", Pay("you", 200m, paidFrom: null));

        Assert.Equal("recordOnly", overpaid.GetProperty("entryMode").GetString());
        Assert.Equal("recordOnly", personal.GetProperty("entryMode").GetString());
        Assert.Equal(0, await EntryCountAsync(host));
        var overview = await host.GetAsync("/api/tax-payments?taxYear=2026");
        Assert.Equal(500m, overview.GetProperty("federalTotal").GetDecimal());
    }

    [Fact]
    public async Task Federal_and_state_totals_stay_apart_and_one_row_cannot_be_both()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");

        await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        await host.PostAsync("/api/tax-payments", Pay("you", 200m, federal: false, state: "Ohio", paidFrom: checking, entry: Mode("new")));
        var both = await host.PostResponseAsync("/api/tax-payments", Pay("you", 100m, federal: true, state: "Ohio", paidFrom: checking, entry: Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);
        Assert.Equal(2, await EntryCountAsync(host));
        var overview = await host.GetAsync("/api/tax-payments?taxYear=2026");
        Assert.Equal(500m, overview.GetProperty("federalTotal").GetDecimal());
        Assert.Equal(200m, overview.GetProperty("stateTotal").GetDecimal());
        var q1 = overview.GetProperty("quarters").EnumerateArray().First();
        Assert.Equal(500m, q1.GetProperty("federal").GetDecimal());
        Assert.Equal(200m, q1.GetProperty("state").GetDecimal());
    }

    [Fact]
    public async Task S_corp_shareholder_posts_to_distributions_and_company_federal_rules_hold()
    {
        await using var host = await OpenAsync("s-corporation");
        var checking = await AccountAsync(host, "1000");
        var shareholder = (await host.PostAsync("/api/shareholders", new { name = "Example Owner" })).GetProperty("id").GetGuid();

        var owner = await host.PostAsync("/api/tax-payments",
            Pay("shareholder", 400m, paidFrom: checking, shareholder: shareholder, entry: Mode("new")));

        Assert.Equal("posted", owner.GetProperty("entryMode").GetString());
        Assert.Equal("Example Owner", owner.GetProperty("shareholderName").GetString());
        Assert.Equal(400m, await BalanceAsync(host, "3300"));

        foreach (var code in new[] { "5600", "5500", "1000" })
        {
            var target = await AccountAsync(host, code);
            var refused = await host.PostResponseAsync("/api/tax-payments",
                Pay("company", 300m, paidFrom: checking, company: target, entry: Mode("new")));
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        var federal = await host.PostAsync("/api/tax-payments",
            Pay("company", 300m, paidFrom: checking, company: await AccountAsync(host, "3100"), entry: Mode("new")));
        Assert.Equal("posted", federal.GetProperty("entryMode").GetString());

        var state = await host.PostAsync("/api/tax-payments",
            Pay("company", 90m, federal: false, state: "Ohio", paidFrom: checking, company: await AccountAsync(host, "5600"), entry: Mode("new")));
        Assert.Equal("posted", state.GetProperty("entryMode").GetString());

        Assert.Equal(3, await EntryCountAsync(host));
        var overview = await host.GetAsync("/api/tax-payments?taxYear=2026");
        Assert.Equal(700m, overview.GetProperty("federalTotal").GetDecimal());
        Assert.Equal(90m, overview.GetProperty("stateTotal").GetDecimal());
    }

    [Fact]
    public async Task Household_never_posts_and_links_only_an_entry_already_in_books()
    {
        await using var host = await OpenAsync("household");
        var checking = await AccountAsync(host, "1000");
        var expense = await AccountAsync(host, "5600");

        var recordOnly = await host.PostAsync("/api/tax-payments", Pay("you", 250m, paidFrom: null));
        Assert.Equal("recordOnly", recordOnly.GetProperty("entryMode").GetString());
        var refused = await host.PostResponseAsync("/api/tax-payments", Pay("you", 250m, paidFrom: checking, entry: Mode("new")));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(0, await EntryCountAsync(host));

        var imported = await PostImportedAsync(host, await ImportRowAsync(host, checking, "Example Tax Office", -250m), expense);
        var linked = await host.PostAsync("/api/tax-payments",
            Pay("you", 250m, paidFrom: checking, entry: Mode("existing", imported)));

        Assert.Equal("linked", linked.GetProperty("entryMode").GetString());
        Assert.Equal(imported, linked.GetProperty("entryId").GetGuid());
        Assert.Equal(1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Post_then_import_is_one_entry()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));

        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},IRS USATAXPYMT,-500.00\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, checking);
        var row = (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single();

        Assert.Equal(saved.GetProperty("entryId").GetGuid(), row.GetProperty("bookedEntryId").GetGuid());
        var posted = await host.PostResponseAsync($"/api/imports/rows/{row.GetProperty("row").GetProperty("id").GetGuid()}/post",
            new { categoryAccountId = await AccountAsync(host, "3200"), reviewed = true });
        Assert.Equal(HttpStatusCode.BadRequest, posted.StatusCode);
        Assert.Equal(1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Import_then_link_imported_debit_adds_no_entry_and_delete_only_untags()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var draws = await AccountAsync(host, "3200");
        var imported = await PostImportedAsync(host, await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m), draws);

        var linked = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("existing", imported)));

        Assert.Equal("linked", linked.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));

        var removed = await host.DeleteResponseAsync($"/api/tax-payments/{linked.GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Wrong_account_linked_debit_is_refused_and_names_the_account()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var officeExpense = await AccountAsync(host, "5600");
        var imported = await PostImportedAsync(host, await ImportRowAsync(host, checking, "Office Supply Co", -500m), officeExpense);

        var refused = await host.PostResponseAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("existing", imported)));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await TestHost.BodyAsync(refused);
        Assert.Contains("Office Expense", body);
        Assert.Contains("reverse it on the Ledger screen", body);
        Assert.Equal(1, await EntryCountAsync(host));

        // The way out the message names: reverse the entry, then the bank line is free to use once.
        await host.PostAsync($"/api/ledger/entries/{imported}/reverse", new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Wrong account" });
        var again = await host.PostResponseAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        var line = await AssertPossibleDuplicateAsync(again);
        // A pending bank line is described from the statement, not from an entry.
        Assert.Contains("Office Supply Co", await TestHost.BodyAsync(again));
        await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("existing", line)));
        Assert.Equal(500m, await BalanceAsync(host, "1000"));
        Assert.Equal(0m, await BalanceAsync(host, "5600"));
    }

    [Fact]
    public async Task Change_reverses_the_old_entry_once_and_posts_the_new_one()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));

        var changed = await host.PutAsync($"/api/tax-payments/{saved.GetProperty("id").GetGuid()}",
            Pay("you", 700m, paidFrom: checking, entry: Mode("new")));

        Assert.Equal("posted", changed.GetProperty("entryMode").GetString());
        Assert.Equal(3, await EntryCountAsync(host));
        Assert.Equal(700m, await BalanceAsync(host, "3200"));
    }

    [Fact]
    public async Task Linked_payment_retags_only_and_refuses_an_amount_that_no_longer_matches()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var draws = await AccountAsync(host, "3200");
        var imported = await PostImportedAsync(host, await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m), draws);
        var linked = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("existing", imported)));
        var route = $"/api/tax-payments/{linked.GetProperty("id").GetGuid()}";

        var retagged = await host.PutAsync(route, Pay("you", 500m, quarter: 2, paidFrom: checking, entry: Mode("existing", imported)));
        Assert.Equal(2, retagged.GetProperty("quarter").GetInt32());
        Assert.Equal("linked", retagged.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));

        var refused = await host.PutResponseAsync(route, Pay("you", 600m, paidFrom: checking, entry: Mode("existing", imported)));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var row = (await host.GetAsync($"/api/tax-payments?taxYear={Day.Year}")).GetProperty("payments")[0];
        Assert.Equal(500m, row.GetProperty("amount").GetDecimal());
        Assert.Equal("linked", row.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Change_in_a_locked_period_is_refused_and_the_original_stays_posted()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        foreach (var period in await host.WithServicesAsync(s => s.GetRequiredService<ILedgerStore>().ListPeriodsAsync()))
            Assert.Equal(HttpStatusCode.OK, (await host.PostResponseAsync($"/api/ledger/periods/{period.Id}/lock")).StatusCode);

        var refused = await host.PutResponseAsync($"/api/tax-payments/{saved.GetProperty("id").GetGuid()}",
            Pay("you", 700m, paidFrom: checking, entry: Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var row = (await host.GetAsync($"/api/tax-payments?taxYear={Day.Year}")).GetProperty("payments")[0];
        Assert.Equal(500m, row.GetProperty("amount").GetDecimal());
        Assert.Equal("posted", row.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));
        Assert.Equal(500m, await BalanceAsync(host, "3200"));
    }

    [Fact]
    public async Task Typed_text_is_masked_before_it_is_stored()
    {
        await using var host = await OpenAsync();

        await host.PostAsync("/api/tax-payments", new
        {
            taxYear = Day.Year, who = "you", federal = false, stateName = "Sample state 123-45-6789", type = "estimated",
            quarter = 1, datePaid = Day, amount = 10m, confirmation = "123-45-6789"
        });

        var saved = (await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().TaxPayments.ToListAsync())).Single();
        Assert.DoesNotContain("123-45-6789", saved.Confirmation);
        Assert.DoesNotContain("123-45-6789", saved.StateName);

        // Owner ruling: the EFTPS number stays readable; an SSN or EIN typed beside it does not.
        var eftps = await host.PostAsync("/api/tax-payments", new
        {
            taxYear = Day.Year, who = "you", federal = true, type = "estimated", quarter = 1, datePaid = Day,
            amount = 11m, confirmation = "240612345678901 SSN 123-45-6789 EIN 12-3456789"
        });
        Assert.Contains("240612345678901", eftps.ToString());
        Assert.DoesNotContain("123-45-6789", eftps.ToString());
        Assert.DoesNotContain("12-3456789", eftps.ToString());
    }

    [Fact]
    public async Task Attached_paper_must_exist()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");

        var refused = await host.PostResponseAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), paper: Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(0, await EntryCountAsync(host));

        var paper = await host.UploadAsync("Date,Description,Amount\n2026-06-15,receipt,-500.00\n", "confirmation.csv");
        var saved = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), paper: paper));
        Assert.Equal(paper, saved.GetProperty("paperId").GetGuid());
    }

    [Fact]
    public async Task Delete_reverses_once_and_a_second_delete_finds_nothing()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        var route = $"/api/tax-payments/{saved.GetProperty("id").GetGuid()}";

        var first = await host.DeleteResponseAsync(route);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(2, await EntryCountAsync(host));
        Assert.Equal(0m, await BalanceAsync(host, "3200"));

        var second = await host.DeleteResponseAsync(route);
        Assert.NotEqual(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(2, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Closed_period_refuses_a_new_posting_and_changes_nothing()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));

        var periods = await host.WithServicesAsync(s => s.GetRequiredService<ILedgerStore>().ListPeriodsAsync());
        foreach (var period in periods)
        {
            var locked = await host.PostResponseAsync($"/api/ledger/periods/{period.Id}/lock");
            Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        }

        var refused = await host.PostResponseAsync("/api/tax-payments", Pay("you", 100m, paidFrom: checking, entry: Mode("new")));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Entry_reversed_on_the_ledger_leaves_the_totals_and_is_marked_in_the_export()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        await host.PostAsync("/api/tax-payments", Pay("you", 200m, paidFrom: null));
        await host.PostAsync($"/api/ledger/entries/{saved.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Paid from the wrong account" });

        var overview = await host.GetAsync($"/api/tax-payments?taxYear={Day.Year}");
        Assert.Equal(200m, overview.GetProperty("federalTotal").GetDecimal());
        Assert.Equal(200m, overview.GetProperty("quarters").EnumerateArray().First().GetProperty("federal").GetDecimal());
        var reversed = overview.GetProperty("payments").EnumerateArray().Single(p => p.GetProperty("amount").GetDecimal() == 500m);
        Assert.True(reversed.GetProperty("entryReversed").GetBoolean());
        Assert.Equal("posted", reversed.GetProperty("entryMode").GetString());

        var csv = await (await host.GetRawAsync($"/api/tax-payments/export?taxYear={Day.Year}")).Content.ReadAsStringAsync();
        var lines = csv.Split("\r\n");
        Assert.EndsWith(",500.00,,reversed,0.00", lines.Single(l => l.Contains(",500.00,")));
        Assert.EndsWith(",200.00,,recordOnly,200.00", lines.Single(l => l.Contains(",200.00,")));
    }

    [Fact]
    public async Task Delete_of_a_reversed_payment_does_not_reverse_its_entry_again()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        var route = $"/api/tax-payments/{saved.GetProperty("id").GetGuid()}";
        await host.PostAsync($"/api/ledger/entries/{saved.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Wrong account" });

        var removed = await host.DeleteResponseAsync(route);

        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(2, await EntryCountAsync(host));
        Assert.Equal(0m, await BalanceAsync(host, "3200"));
    }

    [Fact]
    public async Task Change_of_a_reversed_payment_is_refused_and_posts_nothing()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        var route = $"/api/tax-payments/{saved.GetProperty("id").GetGuid()}";
        await host.PostAsync($"/api/ledger/entries/{saved.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Wrong account" });
        var entries = await EntryCountAsync(host);

        var changed = await host.PutResponseAsync($"/api/tax-payments/{saved.GetProperty("id").GetGuid()}",
            Pay("you", 700m, paidFrom: checking, entry: Mode("new")));

        await AssertRefusedAsync(changed, "entry was reversed");
        Assert.Equal(entries, await EntryCountAsync(host));
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response, string says)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains(says, body.RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Post_new_is_refused_while_an_imported_line_matches_and_using_it_works()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var row = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m);

        var pending = await host.PostResponseAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        Assert.Equal(row, await AssertPossibleDuplicateAsync(pending));
        Assert.Equal(0, await EntryCountAsync(host));

        var imported = await PostImportedAsync(host, row, await AccountAsync(host, "3200"));
        var posted = await host.PostResponseAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        Assert.Equal(row, await AssertPossibleDuplicateAsync(posted));
        var linked = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("existing", imported)));

        Assert.Equal("linked", linked.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));
        Assert.Equal(500m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task Change_onto_an_imported_amount_is_refused_and_the_original_stays()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 400m, paidFrom: checking, entry: Mode("new")));
        var line = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m);
        await PostImportedAsync(host, line, await AccountAsync(host, "3200"));
        var entries = await EntryCountAsync(host);

        var changed = await host.PutResponseAsync($"/api/tax-payments/{saved.GetProperty("id").GetGuid()}",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new")));

        Assert.Equal(line, await AssertPossibleDuplicateAsync(changed));
        Assert.Equal(entries, await EntryCountAsync(host));
        Assert.Equal(900m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task Company_tax_refuses_a_credit_card_account_for_federal_and_state()
    {
        await using var host = await OpenAsync("s-corporation");
        var checking = await AccountAsync(host, "1000");
        var card = await AccountAsync(host, "2300");

        var federal = await host.PostResponseAsync("/api/tax-payments",
            Pay("company", 300m, paidFrom: checking, company: card, entry: Mode("new")));
        var state = await host.PostResponseAsync("/api/tax-payments",
            Pay("company", 90m, federal: false, state: "Ohio", paidFrom: checking, company: card, entry: Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, federal.StatusCode);
        Assert.Contains("card", await TestHost.BodyAsync(federal));
        Assert.Equal(HttpStatusCode.BadRequest, state.StatusCode);
        Assert.Equal(0, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Company_federal_tax_refuses_an_income_account()
    {
        await using var host = await OpenAsync("s-corporation");
        var checking = await AccountAsync(host, "1000");
        var income = await AccountAsync(host, "4000");

        var response = await host.PostResponseAsync("/api/tax-payments",
            Pay("company", 300m, paidFrom: checking, company: income, entry: Mode("new")));

        await AssertRefusedAsync(response, "A company tax can't go to an income account. Pick the account your preparer names.");
        Assert.Equal(0, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Company_state_tax_refuses_an_income_account()
    {
        await using var host = await OpenAsync("s-corporation");
        var checking = await AccountAsync(host, "1000");
        var income = await AccountAsync(host, "4000");

        var response = await host.PostResponseAsync("/api/tax-payments",
            Pay("company", 90m, federal: false, state: "Ohio", paidFrom: checking, company: income, entry: Mode("new")));

        await AssertRefusedAsync(response, "A company tax can't go to an income account. Pick the account your preparer names.");
        Assert.Equal(0, await EntryCountAsync(host));
    }

    [Theory]
    [InlineData("4000", true, "estimated", false, "income account")]
    [InlineData("4000", false, "estimated", false, "income account")]
    [InlineData("2300", true, "overpayment", true, "bank or card account")]
    public async Task Company_payment_that_posts_nothing_still_checks_the_account(
        string code, bool federal, string type, bool withBank, string says)
    {
        await using var host = await OpenAsync("s-corporation");
        Guid? paidFrom = withBank ? await AccountAsync(host, "1000") : null;
        var account = await AccountAsync(host, code);

        var response = await host.PostResponseAsync("/api/tax-payments", Pay("company", 300m, federal: federal,
            state: federal ? null : "Ohio", type: type, paidFrom: paidFrom, company: account));

        await AssertRefusedAsync(response, says);
        var overview = await host.GetAsync($"/api/tax-payments?taxYear={Day.Year}");
        Assert.Equal(0, overview.GetProperty("payments").GetArrayLength());
    }

    [Fact]
    public async Task Linked_entry_reversed_on_the_ledger_leaves_the_totals_and_delete_adds_no_reversal()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var draws = await AccountAsync(host, "3200");
        var imported = await PostImportedAsync(host, await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m), draws);
        await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("existing", imported)));
        await host.PostAsync($"/api/ledger/entries/{imported}/reverse",
            new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Wrong account" });

        var overview = await host.GetAsync($"/api/tax-payments?taxYear={Day.Year}");
        Assert.Equal(0m, overview.GetProperty("federalTotal").GetDecimal());
        var row = overview.GetProperty("payments")[0];
        Assert.Equal("linked", row.GetProperty("entryMode").GetString());
        Assert.True(row.GetProperty("entryReversed").GetBoolean());
        var csv = await (await host.GetRawAsync($"/api/tax-payments/export?taxYear={Day.Year}")).Content.ReadAsStringAsync();
        Assert.EndsWith(",500.00,,reversed,0.00", csv.Split("\r\n").Single(l => l.Contains(",500.00,")));

        var removed = await host.DeleteResponseAsync($"/api/tax-payments/{row.GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(2, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Hand_posted_entry_matches_and_the_refusal_names_it()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var entry = await HandPostAsync(host, checking, -500m);

        var refused = await host.PostResponseAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));

        Assert.Equal(entry, await AssertPossibleDuplicateAsync(refused));
        using var body = JsonDocument.Parse(await refused.Content.ReadAsStringAsync());
        var matched = body.RootElement.GetProperty("matched");
        Assert.Equal(Day.ToString("yyyy-MM-dd"), matched.GetProperty("date").GetString());
        Assert.Equal(-500m, matched.GetProperty("amount").GetDecimal());
        Assert.Equal("Bank payment", matched.GetProperty("memo").GetString());
        Assert.Equal(1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Federal_and_state_of_the_same_amount_on_one_day_both_post_with_the_override()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var line = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m);

        var federal = await host.PostResponseAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));
        Assert.Equal(line, await AssertPossibleDuplicateAsync(federal));
        var federalSaved = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), differentFrom: new[] { line }));

        var state = await host.PostResponseAsync("/api/tax-payments",
            Pay("you", 500m, federal: false, state: "Ohio", paidFrom: checking, entry: Mode("new")));
        Assert.Equal(line, await AssertPossibleDuplicateAsync(state));
        var stateSaved = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, federal: false, state: "Ohio", paidFrom: checking, entry: Mode("new"), differentFrom: new[] { line }));

        Assert.Equal("posted", federalSaved.GetProperty("entryMode").GetString());
        Assert.Equal("posted", stateSaved.GetProperty("entryMode").GetString());
        Assert.Equal(2, await EntryCountAsync(host));
        var overview = await host.GetAsync($"/api/tax-payments?taxYear={Day.Year}");
        Assert.Equal(500m, overview.GetProperty("federalTotal").GetDecimal());
        Assert.Equal(500m, overview.GetProperty("stateTotal").GetDecimal());
        Assert.Equal(StagedRowStatus.Pending, (await StagedRowAsync(host, line)).Status);
    }

    [Fact]
    public async Task Override_is_stored_on_the_payment_and_audited_on_the_new_entry()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var line = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m);

        var saved = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), differentFrom: new[] { line }));

        var stored = (await SavedPaymentsAsync(host)).Single();
        Assert.Contains(line.ToString(), stored.DifferentFromLineIds);
        var entryId = saved.GetProperty("entryId").GetGuid();
        var details = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().LedgerAuditRecords
            .Where(a => a.JournalEntryId == entryId).Select(a => a.Details).ToListAsync());
        Assert.Contains(details, d => d.Contains(line.ToString()));
        Assert.Equal(StagedRowStatus.Pending, (await StagedRowAsync(host, line)).Status);
    }

    [Fact]
    public async Task Overridden_payment_is_not_blocked_again_when_its_money_moves_or_its_line_is_posted()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var line = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m);
        var saved = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), differentFrom: new[] { line }));
        var id = saved.GetProperty("id").GetGuid();

        var moved = await host.PutAsync($"/api/tax-payments/{id}",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), on: Day.AddDays(1)));
        Assert.Equal("posted", moved.GetProperty("entryMode").GetString());

        // The line posts on its own, so the stored id now points at a posted line.
        await host.PostAsync($"/api/imports/rows/{line}/post",
            new { categoryAccountId = await AccountAsync(host, "3200"), reviewed = true, allowSecondTransfer = true });
        var afterPosting = await host.PutAsync($"/api/tax-payments/{id}",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), on: Day));
        Assert.Equal("posted", afterPosting.GetProperty("entryMode").GetString());
    }

    [Fact]
    public async Task Two_matching_lines_each_need_their_own_override()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var first = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m);
        var second = await ImportRowAsync(host, checking, "IRS ESTIMATED PAY", -500m);

        var reported = await AssertPossibleDuplicateAsync(await host.PostResponseAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"))));
        Assert.Contains(reported, new[] { first, second });
        var other = reported == first ? second : first;

        var stillBlocked = await host.PostResponseAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), differentFrom: new[] { reported }));
        Assert.Equal(other, await AssertPossibleDuplicateAsync(stillBlocked));

        var saved = await host.PostAsync("/api/tax-payments",
            Pay("you", 500m, paidFrom: checking, entry: Mode("new"), differentFrom: new[] { reported, other }));
        Assert.Equal("posted", saved.GetProperty("entryMode").GetString());
    }

    [Fact]
    public async Task Use_this_bank_line_posts_a_pending_row_once_and_links_it()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var line = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -500m);

        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("existing", line)));

        Assert.Equal("linked", saved.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));
        Assert.Equal(500m, await BalanceAsync(host, "1000"));
        Assert.Equal(500m, await BalanceAsync(host, "3200"));
        var row = await StagedRowAsync(host, line);
        Assert.Equal(StagedRowStatus.Posted, row.Status);
        Assert.Equal(saved.GetProperty("entryId").GetGuid(), row.JournalEntryId);
    }

    [Fact]
    public async Task Use_this_bank_line_is_refused_when_the_amount_differs_and_posts_nothing()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var line = await ImportRowAsync(host, checking, "IRS USATAXPYMT", -400m);

        var refused = await host.PostResponseAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("existing", line)));

        await AssertRefusedAsync(refused, "can't be used here");
        Assert.Equal(0, await EntryCountAsync(host));
        Assert.Equal(StagedRowStatus.Pending, (await StagedRowAsync(host, line)).Status);
    }

    [Fact]
    public async Task A_repeat_line_flagged_as_duplicate_is_never_a_match()
    {
        await using var host = await OpenAsync();
        var checking = await AccountAsync(host, "1000");
        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},IRS USATAXPYMT,-500.00\n";
        var firstBatch = await host.AddStatementAsync(await host.UploadAsync(csv, "statement.csv"), checking);
        var firstRow = (await host.GetAsync($"/api/imports/{firstBatch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
        // A second file with the same line plus one more, so the upload is not refused as the same paper.
        var again = $"Date,Description,Amount\n{Day:yyyy-MM-dd},IRS USATAXPYMT,-500.00\n{Day:yyyy-MM-dd},GROCERY TEST,-1.00\n";
        var repeatBatch = await host.AddStatementAsync(await host.UploadAsync(again, "statement-again.csv"), checking);
        var repeat = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .SingleAsync(r => r.BatchId == repeatBatch && r.Amount == -500m));
        Assert.Equal(StagedRowStatus.Duplicate, repeat.Status);
        await host.PostAsync($"/api/imports/{firstBatch}/discard");
        Assert.Equal(StagedRowStatus.Discarded, (await StagedRowAsync(host, firstRow)).Status);

        var saved = await host.PostAsync("/api/tax-payments", Pay("you", 500m, paidFrom: checking, entry: Mode("new")));

        Assert.Equal("posted", saved.GetProperty("entryMode").GetString());
        Assert.Equal(1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Confirmation_numbers_stay_readable_only_when_they_are_not_a_card_or_identity_number()
    {
        await using var host = await OpenAsync();
        var texts = new[]
        {
            "378282246310005",   // 15 digits, starts 37, passes Luhn: an American Express number, masked
            "340000000000009",   // 15 digits, starts 34, passes Luhn: masked
            "340000000000001",   // 15 digits, starts 34, fails Luhn: stays readable
            "370000000000001",   // 15 digits, starts 37, fails Luhn: stays readable
            "240612345678901",   // the 15 digit EFTPS number: stays readable
            "SSN 123-45-6789",   // masked
            "EIN 12-3456789",    // masked
            "CARD 4111111111111111", // a 16 digit card: masked
            "REF 12345678901234",    // 14 digits, not a card or identity number: stays readable
            "REF 12345678901234567890", // 20 digits: stays readable
            "REF 30569309025904",    // a 14 digit card (passes Luhn): masked
            "4111 111111111111",     // a card typed in odd groups: masked
            "4 111111111111111",     // a card split after the first digit: masked
            "4111  111111111111",    // a card with a double space: masked
            "123456789012345-123-45-6789",   // an SSN joined to a long number: masked
            "123456789012345-12-3456789",    // an EIN joined to a long number: masked
            "123456789012345-912-70-1234",   // an ITIN joined to a long number: masked
        };
        for (var i = 0; i < texts.Length; i++)
        {
            await host.PostAsync("/api/tax-payments", new
            {
                taxYear = Day.Year, who = "you", federal = true, type = "estimated", quarter = 1, datePaid = Day,
                amount = i + 1m, confirmation = texts[i],
            });
        }

        var saved = (await SavedPaymentsAsync(host)).ToDictionary(p => p.Amount, p => p.Confirmation ?? string.Empty);
        Assert.DoesNotContain("378282246310005", saved[1m]);
        Assert.DoesNotContain("340000000000009", saved[2m]);
        Assert.Contains("340000000000001", saved[3m]);
        Assert.Contains("370000000000001", saved[4m]);
        Assert.Contains("240612345678901", saved[5m]);
        Assert.DoesNotContain("123-45-6789", saved[6m]);
        Assert.DoesNotContain("12-3456789", saved[7m]);
        Assert.DoesNotContain("4111111111111111", saved[8m]);
        Assert.Contains("12345678901234", saved[9m]);
        Assert.Contains("12345678901234567890", saved[10m]);
        Assert.DoesNotContain("30569309025904", saved[11m]);
        Assert.DoesNotContain("111111111111", saved[12m]);
        Assert.DoesNotContain("111111111111111", saved[13m]);
        Assert.DoesNotContain("111111111111", saved[14m]);
        Assert.DoesNotContain("123-45-6789", saved[15m]);
        Assert.DoesNotContain("12-3456789", saved[16m]);
        Assert.DoesNotContain("912-70-1234", saved[17m]);
    }
}
