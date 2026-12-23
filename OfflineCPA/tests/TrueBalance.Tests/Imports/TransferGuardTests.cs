using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Imports;
using Application.Interfaces;
using Application.Ledger;
using Application.Vendors;
using Backend.Endpoints;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Services;
using Infrastructure.Vendors;
using TrueBalance.Tests.Pii;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Imports;

/// <summary>Money moved between two owned accounts shows on both statements. It must reach the books once.</summary>
public sealed class TransferGuardTests
{
    private static readonly DateTime Now = new(2026, 1, 22, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Account Checking = Make("1010", "Fake Checking", AccountType.Asset);
    private static readonly Account Card = Make("2300", "Fake Card", AccountType.Liability);
    private static readonly Account Supplies = Make("5000", "Fake Supplies", AccountType.Expense);

    [Fact]
    public async Task The_second_side_is_refused_and_can_be_matched_to_the_first_entry()
    {
        await using var books = await Books.StartAsync((Checking, -200m), (Card, 200m), (Card, 200m));
        var entryId = await books.PostAsync(0, Card);

        var second = await books.ListedAsync(1);
        Assert.Equal(entryId, second.GetProperty("bookedEntryId").GetGuid());
        Assert.Equal(Checking.Id, second.GetProperty("bookedAccountId").GetGuid());

        foreach (var allowDuplicate in new[] { false, true })
        {
            var refused = await books.TryPostAsync(1, Checking, new { categoryAccountId = Checking.Id, allowDuplicate });
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("Already in your books", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var matched = await books.Client.PostAsJsonAsync($"/api/imports/rows/{books.Rows[1]}/match", new { entryId });
        Assert.True(matched.IsSuccessStatusCode, await matched.Content.ReadAsStringAsync());
        Assert.Equal(1, await books.EntryCountAsync());
        Assert.Equal((StagedRowStatus.Posted, entryId), await books.RowAsync(1));

        // One entry holds one card line, so it can't absorb a second card row.
        Assert.Equal(JsonValueKind.Null, (await books.ListedAsync(2)).GetProperty("bookedEntryId").ValueKind);
        var again = await books.Client.PostAsJsonAsync($"/api/imports/rows/{books.Rows[2]}/match", new { entryId });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task A_side_already_filed_elsewhere_blocks_the_transfer_until_the_person_overrides()
    {
        await using var books = await Books.StartAsync((Checking, -200m), (Card, 200m));
        await books.PostAsync(1, Supplies);

        var refused = await books.TryPostAsync(0, Card, new { categoryAccountId = Card.Id, allowDuplicate = true });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("already has a posted row", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var overridden = await books.TryPostAsync(0, Card, new { categoryAccountId = Card.Id, allowSecondTransfer = true });
        Assert.True(overridden.IsSuccessStatusCode, await overridden.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_reversed_entry_does_not_block_the_second_side()
    {
        await using var books = await Books.StartAsync((Checking, -200m), (Card, 200m));
        var entryId = await books.PostAsync(0, Card);
        await books.ReverseAsync(entryId);

        Assert.Equal(JsonValueKind.Null, (await books.ListedAsync(1)).GetProperty("bookedEntryId").ValueKind);
        await books.PostAsync(1, Checking);
    }

    [Fact]
    public async Task Reversing_an_entry_two_rows_share_unposts_both_rows()
    {
        await using var books = await Books.StartAsync((Checking, -200m), (Card, 200m));
        var entryId = await books.PostAsync(0, Card);
        var matched = await books.Client.PostAsJsonAsync($"/api/imports/rows/{books.Rows[1]}/match", new { entryId });
        Assert.True(matched.IsSuccessStatusCode, await matched.Content.ReadAsStringAsync());

        await books.ReverseAsync(entryId);

        foreach (var index in new[] { 0, 1 })
        {
            var (status, entry) = await books.RowAsync(index);
            Assert.Equal(StagedRowStatus.Pending, status);
            Assert.Equal(Guid.Empty, entry);
        }
        await books.PostAsync(0, Card);
    }

    [Fact]
    public async Task A_reversal_cannot_be_reversed_and_double_the_money_its_row_can_post_again()
    {
        await using var books = await Books.StartAsync((Checking, -200m));
        var entryId = await books.PostAsync(0, Card);
        await books.ReverseAsync(entryId);
        var reversalId = await books.ReversalOfAsync(entryId);

        await Assert.ThrowsAsync<Domain.Ledger.LedgerRuleException>(() => books.ReverseAsync(reversalId));
    }

    private static Account Make(string code, string name, AccountType type) => new() { Code = code, Name = name, Type = type };

    private sealed class Books : IAsyncDisposable
    {
        private WebApplication _app = null!;
        public HttpClient Client { get; private set; } = null!;
        public List<Guid> Rows { get; } = new();
        private readonly List<Guid> _batches = new();

        /// <summary>One staged batch per side, two days apart.</summary>
        public static async Task<Books> StartAsync(params (Account Account, decimal Amount)[] sides)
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
            builder.Services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
            builder.Services.AddScoped<ReverseEntry>();
            builder.Services.AddScoped<ImportStatement>();
            builder.Services.AddScoped<PreviewCsvLayout>();
            builder.Services.AddScoped<DiscardStagedBatch>();
            var books = new Books { _app = builder.Build() };
            books._app.MapImportEndpoints();
            await books._app.StartAsync();
            books.Client = books._app.GetTestClient();

            using var scope = books._app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            db.AddRange(Copy(Checking), Copy(Card), Copy(Supplies),
                Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
            await db.SaveChangesAsync();
            var imports = scope.ServiceProvider.GetRequiredService<IImportStore>();
            var day = 10;
            foreach (var side in sides)
            {
                var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", Now);
                batch.MarkStaged();
                await imports.AddBatchAsync(batch);
                var row = StagedRow.Stage(batch, side.Account.Id, 1, new DateOnly(2026, 1, day), "Move money", side.Amount, null, false);
                day += 2;
                await imports.AddRowsAsync(new[] { row });
                books.Rows.Add(row.Id);
                books._batches.Add(batch.Id);
            }
            await imports.SaveChangesAsync();
            return books;
        }

        private static Account Copy(Account a) => new() { Id = a.Id, Code = a.Code, Name = a.Name, Type = a.Type };

        public async Task<JsonElement> ListedAsync(int side)
            => (await Client.GetFromJsonAsync<JsonElement>($"/api/imports/{_batches[side]}/rows")).EnumerateArray().Single();

        public Task<HttpResponseMessage> TryPostAsync(int side, Account category, object body)
            => Client.PostAsJsonAsync($"/api/imports/rows/{Rows[side]}/post", body);

        public async Task<Guid> PostAsync(int side, Account category)
        {
            var response = await TryPostAsync(side, category, new { categoryAccountId = category.Id });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        public async Task ReverseAsync(Guid entryId)
        {
            using var scope = _app.Services.CreateScope();
            var entry = (await scope.ServiceProvider.GetRequiredService<ILedgerStore>().FindEntryAsync(entryId))!;
            await scope.ServiceProvider.GetRequiredService<ReverseEntry>()
                .HandleAsync(new ReverseEntryCommand(entryId, entry.Date, "Fake reversal", "local"));
        }

        public async Task<Guid> ReversalOfAsync(Guid entryId)
        {
            using var scope = _app.Services.CreateScope();
            return (await scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>()
                .JournalEntries.SingleAsync(e => e.ReversesEntryId == entryId)).Id;
        }

        public async Task<int> EntryCountAsync()
        {
            using var scope = _app.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync();
        }

        public async Task<(StagedRowStatus, Guid)> RowAsync(int side)
        {
            using var scope = _app.Services.CreateScope();
            var row = await scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>()
                .StagedRows.SingleAsync(r => r.Id == Rows[side]);
            return (row.Status, row.JournalEntryId ?? Guid.Empty);
        }

        public async ValueTask DisposeAsync() => await _app.DisposeAsync();
    }
}
