using System.Net;
using System.Text.Json;
using Application.Expenses;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Expenses;

/// <summary>TD-055: household books post without a purpose, and each movement of money reaches the books once.</summary>
public sealed partial class HouseholdBooksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-household", Guid.NewGuid().ToString("N"));

    public HouseholdBooksTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<TestHost> OpenAsync(string kind = "household")
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        return host;
    }

    private static async Task<Guid> IdAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private static async Task<Guid> AddExpenseAsync(TestHost host, string paidWith = "Debit", string purpose = "")
    {
        var paper = await host.UploadAsync($"Date,Paid To,Amount,Purpose,Paid With\n03/02/2026,Sample clinic,300.00,{purpose},{paidWith}\n", "expenses.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "expense-report" });
        var fieldMap = new[] { "date", "paidTo", "amount", "purpose", "paidWith" }
            .Select((name, column) => (name, column)).ToDictionary(f => f.name, f => (object?)new { f.column });
        await host.PostAsync($"/api/papers/{paper}/template",
            new { templateId = (Guid?)null, name = "Sample expense layout", fieldMap, options = (object?)null });
        await host.PostAsync($"/api/papers/{paper}/add", new { });
        return (await host.GetAsync("/api/expenses")).EnumerateArray().Single().GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> PickAndPostAsync(TestHost host, Guid expense, string category, string from)
    {
        await host.PutAsync($"/api/expenses/{expense}",
            new { categoryAccountId = await IdAsync(host, category), creditAccountId = await IdAsync(host, from) });
        return await host.PostAsync($"/api/expenses/{expense}/post", new { });
    }

    private static Task<Guid> StatementAsync(TestHost host, Guid account, string amount)
        => host.UploadAsync($"Date,Description,Amount\n2026-03-02,Sample clinic,{amount}\n", "statement.csv")
            .ContinueWith(paper => host.AddStatementAsync(paper.Result, account)).Unwrap();

    private static async Task<JsonElement> RowAsync(TestHost host, Guid batch)
        => (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single();

    private static string? Booked(JsonElement row)
        => row.TryGetProperty("bookedEntryId", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;

    private static Task<int> EntriesAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    /// <summary>Saves real request and response shapes for the screen builder, when TD055_ROUTES names a file.</summary>
    private static readonly Dictionary<string, object?> Routes = new();

    private static void Record(string route, object? request, JsonElement response)
    {
        if (Environment.GetEnvironmentVariable("TD055_ROUTES") is not { Length: > 0 } path) return;
        lock (Routes)
        {
            Routes[route] = new { request, response };
            File.WriteAllText(path, JsonSerializer.Serialize(Routes, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    [Fact]
    public async Task A_household_expense_posts_with_no_purpose_and_a_later_bank_line_is_the_same_entry()
    {
        await using var host = await OpenAsync();
        var checking = await IdAsync(host, "1000");
        var expense = await AddExpenseAsync(host);
        var listed = (await host.GetAsync("/api/expenses")).EnumerateArray().Single();
        Assert.Equal("readyToPost", listed.GetProperty("status").GetString());
        Assert.Equal("debitOrBank", listed.GetProperty("paidWith").GetString());
        Record("GET /api/books/settings", null, await host.GetAsync("/api/books/settings"));
        Record("GET /api/expenses", null, await host.GetAsync("/api/expenses"));

        var posted = await PickAndPostAsync(host, expense, "5400", "1000");
        var entry = posted.GetProperty("entryId").GetString();

        var row = await RowAsync(host, await StatementAsync(host, checking, "-300.00"));
        Assert.Equal(entry, Booked(row));
        Assert.Equal(1, await EntriesAsync(host));
    }

    [Fact]
    public async Task A_posted_bank_line_is_matched_by_the_expense_added_after_it()
    {
        await using var host = await OpenAsync();
        var checking = await IdAsync(host, "1000");
        var batch = await StatementAsync(host, checking, "-300.00");
        var rowId = (await RowAsync(host, batch)).GetProperty("row").GetProperty("id").GetGuid();
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = await IdAsync(host, "5400"), reviewed = true });

        var expense = await AddExpenseAsync(host);
        var result = await host.PostAsync($"/api/expenses/{expense}/post", new { });

        Assert.False(result.GetProperty("posted").GetBoolean());
        Assert.Equal(1, await EntriesAsync(host));
    }

    [Theory]
    [InlineData("1000", "300.00")] // a deposit of the same size
    [InlineData("2000", "-300.00")] // a card charge
    public async Task A_deposit_or_card_row_never_matches_a_debit_expense(string account, string amount)
    {
        await using var host = await OpenAsync();
        await StatementAsync(host, await IdAsync(host, account), amount);

        await AddExpenseAsync(host);

        var listed = (await host.GetAsync("/api/expenses")).EnumerateArray().Single();
        Assert.Equal("readyToPost", listed.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Business_books_still_refuse_a_blank_purpose()
    {
        await using var host = await OpenAsync("sole-proprietor");
        var expense = await AddExpenseAsync(host, "Cash");
        await host.PutAsync($"/api/expenses/{expense}",
            new { categoryAccountId = await IdAsync(host, "5800"), creditAccountId = await IdAsync(host, "1000") });

        var refused = await host.PostResponseAsync($"/api/expenses/{expense}/post", new { });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("business purpose", await TestHost.BodyAsync(refused), StringComparison.Ordinal);
        Assert.Equal(0, await EntriesAsync(host));

        var moneyIn = await host.PostResponseAsync("/api/money-in", new
        {
            date = "2026-03-02", receivedFrom = "Sample payer", amount = 5m, intoAccountId = await IdAsync(host, "1000"),
            categoryAccountId = await IdAsync(host, "4000"), entry = new { mode = "new" },
        });
        Assert.Contains("household", await TestHost.BodyAsync(moneyIn), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Money_in_posts_once_holds_the_bank_line_and_links_a_posted_line_without_a_second_entry()
    {
        await using var host = await OpenAsync();
        var checking = await IdAsync(host, "1000");
        var wages = await IdAsync(host, "4000");
        object Body(decimal amount, object entry, Guid category) => new
        {
            date = "2026-03-02", receivedFrom = "Sample payer", amount, intoAccountId = checking,
            categoryAccountId = category, entry,
        };

        var request = Body(300m, new { mode = "new" }, wages);
        var made = await host.PostAsync("/api/money-in", request);
        Record("POST /api/money-in", request, made);
        var row = await RowAsync(host, await StatementAsync(host, checking, "300.00"));
        Assert.Equal(made.GetProperty("entryId").GetString(), Booked(row));

        // The other order: the statement line is posted first, then recorded as money in.
        var batch = await StatementAsync(host, checking, "450.00");
        var rowId = (await RowAsync(host, batch)).GetProperty("row").GetProperty("id").GetGuid();
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = wages, reviewed = true });
        var candidates = await host.GetAsync($"/api/links/candidates?accountId={checking}&amount=450&date=2026-03-03");
        Record("GET /api/links/candidates?accountId&amount&date", null, candidates);
        var existing = new { mode = "existing", entryId = candidates.EnumerateArray().Single().GetProperty("entryId").GetGuid() };

        var wrong = await host.PostResponseAsync("/api/money-in", Body(450m, existing, await IdAsync(host, "4100")));
        Assert.Contains("That entry is filed under Salary and Wages.", await TestHost.BodyAsync(wrong), StringComparison.Ordinal);
        var linkRequest = Body(450m, existing, wages);
        Record("POST /api/money-in (existing)", linkRequest, await host.PostAsync("/api/money-in", linkRequest));

        Assert.Equal(2, await EntriesAsync(host));
        Assert.Empty((await host.GetAsync($"/api/links/candidates?accountId={checking}&amount=450&date=2026-03-03")).EnumerateArray());
    }

    [Fact]
    public async Task A_link_that_cannot_be_saved_takes_its_entry_back_out()
    {
        await using var host = await OpenAsync();
        var request = new LinkRequest("money-in", Guid.NewGuid(), LinkRole.Origin, new DateOnly(2026, 3, 2),
            await IdAsync(host, "1000"), 10m, await IdAsync(host, "4000"), "Sample payer", new EntryChoice("new"));
        Task<Guid> Post() => host.WithServicesAsync(s => s.GetRequiredService<BookLinking>().PostAsync(request));
        await Post();

        await Assert.ThrowsAsync<DbUpdateException>(Post);

        Assert.Equal(1, await EntriesAsync(host));
    }

    [Fact]
    public async Task An_insurance_deposit_in_income_moves_off_healthcare_once_and_answering_no_takes_it_back()
    {
        await using var host = await OpenAsync();
        var checking = await IdAsync(host, "1000");
        var expense = await AddExpenseAsync(host);
        await PickAndPostAsync(host, expense, "5400", "1000");
        var deposit = (await host.PostAsync("/api/money-in", new
        {
            date = "2026-04-02", receivedFrom = "Sample insurer", amount = 120m, intoAccountId = checking,
            categoryAccountId = await IdAsync(host, "4100"), entry = new { mode = "new" },
        })).GetProperty("entryId").GetGuid();
        async Task<decimal> BalanceAsync(string code) => (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty("balance").GetDecimal();
        async Task<JsonElement> AnswerAsync(object body)
        {
            var response = await host.PatchAsync($"/api/expenses/{expense}", body);
            Record("PATCH /api/expenses/{id}", body, response);
            return response;
        }

        await AnswerAsync(new { insuranceAnswer = "yes" });
        var link = new { depositEntryId = deposit };
        Record("POST /api/expenses/{id}/insurance", link, await host.PostAsync($"/api/expenses/{expense}/insurance", link));
        Assert.Equal(180m, await BalanceAsync("5400"));
        Assert.Equal(0m, await BalanceAsync("4100"));
        var again = await host.PostResponseAsync($"/api/expenses/{expense}/insurance", link);
        Assert.False(again.IsSuccessStatusCode);

        await AnswerAsync(new { insuranceAnswer = "no" });
        Assert.Equal(300m, await BalanceAsync("5400"));
        Assert.Equal(-180m, await BalanceAsync("1000")); // the deposit itself stays: -300 + 120
    }

    [Fact]
    public async Task Household_books_saved_before_this_open_with_their_rows_ready()
    {
        var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
            .UseSqlite($"Data Source={Path.Combine(_root, "old.db")};Pooling=False").Options;
        var now = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);
        await using (var db = new SqliteOfflineCPADbContext(options))
        {
            await db.Database.MigrateAsync();
            db.BookSettings.Add(new BookSettings { Chart = "household", TaxYear = 2026 });
            db.Expenses.Add(ExpenseRecord.Stage(new DateOnly(2026, 3, 2), "Sample shop", 5m, "", PaidWith.Cash, false, null, now));
            db.Expenses.Add(ExpenseRecord.Stage(new DateOnly(2026, 3, 2), "Sample stall", 6m, "", PaidWith.NotKnown, false, null, now));
            await db.SaveChangesAsync();
            await db.GetService<IMigrator>().MigrateAsync("PurgeStoredTaxIds");
        }

        await using var reopened = new SqliteOfflineCPADbContext(options);
        await reopened.Database.MigrateAsync();

        var rows = (await reopened.Expenses.ToListAsync()).OrderBy(e => e.Amount).ToList();
        Assert.Equal(new[] { ExpenseStatus.ReadyToPost, ExpenseStatus.NeedsPaidWith }, rows.Select(e => e.Status));
        Assert.All(rows, e => Assert.False(e.PurposeRequired));
    }
}
