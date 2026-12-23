using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Expenses;
using Application.Imports;
using Application.Interfaces;
using Application.Ledger;
using Application.Vendors;
using Backend.Endpoints;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Domain.Pii;
using Infrastructure.Data;
using Infrastructure.Services;
using Infrastructure.Vendors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Imports;

/// <summary>Purpose save, split post, and the matched-transfer label on the import review.</summary>
public sealed class StatementImportReviewTests
{
    private static readonly DateTime Now = new(2026, 1, 22, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task A_typed_purpose_is_the_value_that_is_saved()
    {
        var expenses = new FakeExpenseStore();
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23m, "Old note", PaidWith.Cash, false, null, Now);
        expense.SetCategory(Guid.NewGuid());
        await expenses.AddAsync(expense);
        var update = new UpdateExpense(expenses, new InMemoryLedgerStore(), new FakeImportStore(), new KeepText(), new FakeClock());

        const string typed = "Client site visit";
        var saved = await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, typed, null, null, null));

        Assert.Equal(typed, saved.Purpose);
        Assert.Equal(typed, (await expenses.FindAsync(expense.Id))!.Purpose);
    }

    [Fact]
    public async Task Split_lines_must_equal_the_row_total_before_one_balanced_entry_is_posted()
    {
        var bank = Account("2010", "Fake Card", AccountType.Liability);
        var supplies = Account("5000", "Fake Supplies", AccountType.Expense);
        var meals = Account("5100", "Fake Meals", AccountType.Expense);
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod(), new[] { bank, supplies, meals });
        var imports = new FakeImportStore();
        var batch = Batch();
        await imports.AddBatchAsync(batch);
        var row = StagedRow.Stage(batch, bank.Id, 1, new DateOnly(2026, 1, 22), "Fake market", -48m, null, false);
        await imports.AddRowsAsync(new[] { row });
        var split = new SplitStagedRow(imports, ledger, new FakeExpenseStore(), new FakeClock(Now), new KeepText());

        var shortLines = new[] { new SplitLine(supplies.Id, 30m), new SplitLine(meals.Id, 12m) };
        var blocked = await split.ReviewAsync(row.Id, shortLines);
        Assert.False(blocked.CanPost);
        Assert.Equal(48m, blocked.RowTotal);
        Assert.Equal(42m, blocked.LinesTotal);
        await Assert.ThrowsAsync<LedgerRuleException>(() => split.PostAsync(row.Id, shortLines, false, false, "local"));
        Assert.Equal(-48m, row.Amount);
        Assert.Equal(StagedRowStatus.Pending, row.Status);

        var full = new[] { new SplitLine(supplies.Id, 30m), new SplitLine(meals.Id, 18m) };
        Assert.True((await split.ReviewAsync(row.Id, full)).CanPost);
        var entryId = await split.PostAsync(row.Id, full, false, false, "local");
        var entry = await ledger.FindEntryAsync(entryId);
        Assert.NotNull(entry);
        Assert.Equal(JournalEntryStatus.Posted, entry!.Status);
        Assert.Equal(0m, entry.Imbalance);
        Assert.Equal(3, entry.Postings.Count);
        Assert.Contains(entry.Postings, p => p.AccountId == bank.Id && p.Amount == -48m);
        Assert.Contains(entry.Postings, p => p.AccountId == supplies.Id && p.Amount == 30m);
        Assert.Contains(entry.Postings, p => p.AccountId == meals.Id && p.Amount == 18m);
        Assert.Equal(-48m, row.Amount);
        Assert.Equal(StagedRowStatus.Posted, row.Status);
        var lines = await ledger.GetLedgerLinesAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(3, lines.Count);
        Assert.All(lines, line => Assert.Equal(entryId, line.EntryId));
    }

    [Fact]
    public async Task Owned_accounts_within_five_days_are_labeled_a_matched_transfer_until_unmatched()
    {
        var checking = Account("1010", "Fake Checking", AccountType.Asset);
        var cash = Account("1000", "Fake Cash", AccountType.Asset);
        var (imports, ledger, rows) = await StageAsync(
            new[] { checking, cash },
            (checking.Id, new DateOnly(2026, 1, 10), -200m),
            (cash.Id, new DateOnly(2026, 1, 15), 200m));
        var review = new ImportReview(imports, ledger, new FakeExpenseStore());

        var left = await review.ForBatchAsync(rows[0].BatchId);
        var right = await review.ForBatchAsync(rows[1].BatchId);
        Assert.Equal(ImportReview.MatchedTransferLabel, Assert.Single(left).Label);
        Assert.Equal(ImportReview.MatchedTransferLabel, Assert.Single(right).Label);

        review.Unmatch(rows[0].Id, rows[1].Id);
        Assert.Null(Assert.Single(await review.ForBatchAsync(rows[0].BatchId)).Label);
        Assert.Null(Assert.Single(await review.ForBatchAsync(rows[1].BatchId)).Label);
    }

    [Fact]
    public async Task Rows_outside_the_window_or_not_an_owned_opposite_pair_stay_ordinary()
    {
        var checking = Account("1010", "Fake Checking", AccountType.Asset);
        var cash = Account("1000", "Fake Cash", AccountType.Asset);
        var other = Account("1020", "Fake Savings", AccountType.Asset);

        var tooFar = await StageAsync(
            new[] { checking, cash },
            (checking.Id, new DateOnly(2026, 1, 10), -200m),
            (cash.Id, new DateOnly(2026, 1, 16), 200m));
        Assert.Null(Assert.Single(await new ImportReview(tooFar.Imports, tooFar.Ledger, new FakeExpenseStore()).ForBatchAsync(tooFar.Rows[0].BatchId)).Label);

        var sameSign = await StageAsync(
            new[] { checking, cash },
            (checking.Id, new DateOnly(2026, 1, 10), -200m),
            (cash.Id, new DateOnly(2026, 1, 12), -200m));
        Assert.Null(Assert.Single(await new ImportReview(sameSign.Imports, sameSign.Ledger, new FakeExpenseStore()).ForBatchAsync(sameSign.Rows[0].BatchId)).Label);

        var sameAccount = await StageAsync(
            new[] { checking },
            (checking.Id, new DateOnly(2026, 1, 10), -200m),
            (checking.Id, new DateOnly(2026, 1, 11), 200m));
        Assert.Null(Assert.Single(await new ImportReview(sameAccount.Imports, sameAccount.Ledger, new FakeExpenseStore()).ForBatchAsync(sameAccount.Rows[0].BatchId)).Label);

        var notOwned = await StageAsync(
            new[] { checking },
            (checking.Id, new DateOnly(2026, 1, 10), -200m),
            (other.Id, new DateOnly(2026, 1, 12), 200m));
        Assert.Null(Assert.Single(await new ImportReview(notOwned.Imports, notOwned.Ledger, new FakeExpenseStore()).ForBatchAsync(notOwned.Rows[0].BatchId)).Label);
    }

    [Fact]
    public async Task The_rows_route_returns_the_transfer_label_and_refuses_a_split_that_does_not_add_up()
    {
        var name = Guid.NewGuid().ToString("N");
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<OfflineCPADbContext>(o => o.UseInMemoryDatabase(name));
        builder.Services.AddScoped<ILedgerStore, EfLedgerStore>();
        builder.Services.AddScoped<IImportStore, EfImportStore>();
        builder.Services.AddScoped<IExpenseStore, EfExpenseStore>();
        builder.Services.AddScoped<IVendorStore, EfVendorStore>();
        builder.Services.AddScoped<IVendorPaymentStore, EfVendorPaymentStore>();
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddSingleton<IPiiMasker, MaskingPiiMasker>();
        builder.Services.AddSingleton<ImportReviewMemory>();
        builder.Services.AddScoped<ImportReview>();
        builder.Services.AddScoped<SplitStagedRow>();
        builder.Services.AddScoped<PostStagedRow>();
        builder.Services.AddScoped<MatchStagedRow>();
        builder.Services.AddScoped<ImportStatement>();
        builder.Services.AddScoped<PreviewCsvLayout>();
        builder.Services.AddScoped<DiscardStagedBatch>();
        await using var app = builder.Build();
        app.MapImportEndpoints();
        await app.StartAsync();
        var client = app.GetTestClient();

        var checking = Account("1010", "Fake Checking", AccountType.Asset);
        var cash = Account("1000", "Fake Cash", AccountType.Asset);
        var supplies = Account("5000", "Fake Supplies", AccountType.Expense);
        var meals = Account("5100", "Fake Meals", AccountType.Expense);
        Guid outId;
        Guid inId;
        Guid batchId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            db.AddRange(checking, cash, supplies, meals, Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
            await db.SaveChangesAsync();
            var imports = scope.ServiceProvider.GetRequiredService<IImportStore>();
            var outBatch = Batch();
            var inBatch = Batch();
            await imports.AddBatchAsync(outBatch);
            await imports.AddBatchAsync(inBatch);
            var outRow = StagedRow.Stage(outBatch, checking.Id, 1, new DateOnly(2026, 1, 10), "Move between own accounts", -200m, null, false);
            var inRow = StagedRow.Stage(inBatch, cash.Id, 1, new DateOnly(2026, 1, 12), "Move between own accounts", 200m, null, false);
            await imports.AddRowsAsync(new[] { outRow, inRow });
            await imports.SaveChangesAsync();
            outId = outRow.Id;
            inId = inRow.Id;
            batchId = outBatch.Id;
        }

        var listed = await client.GetFromJsonAsync<JsonElement>($"/api/imports/{batchId}/rows");
        var first = listed.EnumerateArray().Single();
        Assert.Equal(ImportReview.MatchedTransferLabel, first.GetProperty("label").GetString());
        Assert.False(first.GetProperty("canPost").GetBoolean());
        Assert.Equal(0, first.GetProperty("splitLines").GetArrayLength());

        var refused = await client.PostAsJsonAsync($"/api/imports/rows/{outId}/post", new
        {
            categoryAccountId = supplies.Id,
            splitLines = new[]
            {
                new { categoryAccountId = supplies.Id, amount = 100m },
                new { categoryAccountId = meals.Id, amount = 50m }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var error = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("equal the row total", error.GetProperty("error").GetString(), StringComparison.Ordinal);

        var afterSplit = (await client.GetFromJsonAsync<JsonElement>($"/api/imports/{batchId}/rows")).EnumerateArray().Single();
        Assert.False(afterSplit.GetProperty("canPost").GetBoolean());
        Assert.Equal(150m, afterSplit.GetProperty("splitLines").EnumerateArray().Sum(line => line.GetProperty("amount").GetDecimal()));
        Assert.Equal(ImportReview.MatchedTransferLabel, afterSplit.GetProperty("label").GetString());

        var unmatch = await client.PostAsJsonAsync($"/api/imports/rows/{outId}/unmatch", new { otherRowId = inId });
        Assert.Equal(HttpStatusCode.OK, unmatch.StatusCode);
        var afterUnmatch = (await client.GetFromJsonAsync<JsonElement>($"/api/imports/{batchId}/rows")).EnumerateArray().Single();
        Assert.Equal(JsonValueKind.Null, afterUnmatch.GetProperty("label").ValueKind);

        var posted = await client.PostAsJsonAsync($"/api/imports/rows/{outId}/post", new
        {
            categoryAccountId = supplies.Id,
            splitLines = new[]
            {
                new { categoryAccountId = supplies.Id, amount = 120m },
                new { categoryAccountId = meals.Id, amount = 80m }
            }
        });
        Assert.True(posted.IsSuccessStatusCode, await posted.Content.ReadAsStringAsync());
        using var check = app.Services.CreateScope();
        var saved = check.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        var entryCount = await saved.JournalEntries.CountAsync();
        var postings = await saved.Postings.ToListAsync();
        var row = await saved.StagedRows.SingleAsync(r => r.Id == outId);
        Assert.Equal(1, entryCount);
        Assert.Equal(3, postings.Count);
        Assert.Equal(0m, postings.Sum(p => p.Amount));
        Assert.Equal(-200m, row.Amount);
        Assert.Equal(StagedRowStatus.Posted, row.Status);
    }

    private static Account Account(string code, string name, AccountType type)
        => new() { Code = code, Name = name, Type = type };

    private static ImportBatch Batch()
    {
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", Now);
        batch.MarkStaged();
        return batch;
    }

    private static async Task<(FakeImportStore Imports, InMemoryLedgerStore Ledger, List<StagedRow> Rows)> StageAsync(
        IReadOnlyList<Account> owned, params (Guid AccountId, DateOnly Date, decimal Amount)[] sides)
    {
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod(), owned);
        var imports = new FakeImportStore();
        var rows = new List<StagedRow>();
        var number = 1;
        foreach (var side in sides)
        {
            var batch = Batch();
            await imports.AddBatchAsync(batch);
            var row = StagedRow.Stage(batch, side.AccountId, number++, side.Date, "Move between own accounts", side.Amount, null, false);
            await imports.AddRowsAsync(new[] { row });
            rows.Add(row);
        }
        return (imports, ledger, rows);
    }

    /// <summary>Hands text through so the test sees the purpose the caller typed.</summary>
    private sealed class KeepText : IPiiMasker
    {
        public string Mask(string text) => text;
        public PiiMaskingResult MaskDetailed(string text) => new(text, Array.Empty<MaskedValue>());
        public void Reload() { }
    }
}
