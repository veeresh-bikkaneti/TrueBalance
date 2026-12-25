using System.Net;
using System.Net.Http.Json;
using Application.Interfaces;
using Application.Ledger;
using Backend.Endpoints;
using Domain.Entities;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Ledger;

/// <summary>Account register and entry search against the encrypted SQLite store.</summary>
public sealed class RegisterSearchTests : SqliteStoreTestBase
{
    private static readonly DateOnly January = new(2026, 1, 10);
    private static readonly DateOnly June15 = new(2026, 6, 15);
    private static readonly DateOnly June16 = new(2026, 6, 16);
    private static readonly DateOnly June20 = new(2026, 6, 20);
    private static readonly DateOnly June21 = new(2026, 6, 21);
    private static readonly DateOnly June1 = new(2026, 6, 1);
    private static readonly DateOnly June30 = new(2026, 6, 30);
    private static readonly DateOnly July1 = new(2026, 7, 1);

    [Fact]
    public async Task Register_starts_from_lines_before_the_range_and_links_a_reversal()
    {
        var keys = new TestBooksKeyStore();
        var seeded = await SeedAsync(keys);

        using (var provider = Provider(keys))
        using (var scope = new Scope(provider))
        {
            var store = new EfLedgerStore(scope.Db);
            var register = await new GetAccountRegister(store).HandleAsync(seeded.Checking.Id, June1, June30);

            Assert.NotNull(register);
            Assert.Equal(100m, register!.OpeningBalance);
            Assert.Equal(3, register.Rows.Count);

            var purchase = register.Rows[0];
            Assert.Equal(June15, purchase.Date);
            Assert.Equal("CHK-1042", purchase.Reference);
            Assert.Equal("Fake Vendor 1 purchase", purchase.Memo);
            Assert.Null(purchase.Debit);
            Assert.Equal(40m, purchase.Credit);
            Assert.Equal(60m, purchase.Balance);
            Assert.Equal(seeded.PurchaseId, purchase.EntryId);
            Assert.Null(purchase.ReversesEntryId);

            var reversal = register.Rows[1];
            Assert.Equal(June16, reversal.Date);
            Assert.Equal("CHK-1042-R", reversal.Reference);
            Assert.Equal("Fake reversal", reversal.Memo);
            Assert.Equal(40m, reversal.Debit);
            Assert.Null(reversal.Credit);
            Assert.Equal(100m, reversal.Balance);
            Assert.Equal(seeded.ReversalId, reversal.EntryId);
            Assert.Equal(seeded.PurchaseId, reversal.ReversesEntryId);

            var note = register.Rows[2];
            Assert.Equal(June20, note.Date);
            Assert.Null(note.Reference);
            Assert.Equal("CHK-1042 note", note.Memo);
            Assert.Null(note.Debit);
            Assert.Equal(18m, note.Credit);
            Assert.Equal(82m, note.Balance);

            var cutOff = await new GetAccountRegister(store).HandleAsync(seeded.Checking.Id, June1, June15);
            Assert.Equal(100m, cutOff!.OpeningBalance);
            var onlyPurchase = Assert.Single(cutOff.Rows);
            Assert.Equal(60m, onlyPurchase.Balance);

            var after = await new GetAccountRegister(store).HandleAsync(seeded.Checking.Id, July1, new DateOnly(2026, 7, 31));
            Assert.Equal(82m, after!.OpeningBalance);
            Assert.Empty(after.Rows);

            var whole = await new GetAccountRegister(store).HandleAsync(seeded.Checking.Id, null, null);
            Assert.Equal(0m, whole!.OpeningBalance);
            Assert.Equal(4, whole.Rows.Count);
            Assert.Equal(100m, whole.Rows[0].Debit);
            Assert.Equal(82m, whole.Rows[^1].Balance);
            Assert.DoesNotContain(whole.Rows, row => row.EntryId == seeded.DraftId);

            Assert.Null(await new GetAccountRegister(store).HandleAsync(Guid.NewGuid(), June1, June30));
        }

        SqliteConnection.ClearAllPools();
        await using var app = await HostAsync(keys);
        var client = app.GetTestClient();

        var response = await client.GetAsync(
            $"/api/ledger/accounts/{seeded.Checking.Id}/register?from=2026-06-01&to=2026-06-30");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AccountRegister>();
        Assert.NotNull(body);
        Assert.Equal(100m, body!.OpeningBalance);
        Assert.Equal(seeded.PurchaseId, body.Rows[1].ReversesEntryId);

        var missing = await client.GetAsync($"/api/ledger/accounts/{Guid.NewGuid()}/register");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Search_filters_date_amount_memo_and_the_entry_reference()
    {
        var keys = new TestBooksKeyStore();
        var seeded = await SeedAsync(keys);

        using (var provider = Provider(keys))
        using (var scope = new Scope(provider))
        {
            var search = new SearchJournalEntries(new EfLedgerStore(scope.Db));

            var byReference = await search.HandleAsync(new JournalSearch(null, null, null, null, "chk-1042"));
            Assert.Equal(new[] { seeded.PurchaseId, seeded.ReversalId }, byReference.Select(h => h.EntryId));
            Assert.Equal(new[] { "CHK-1042", "CHK-1042-R" }, byReference.Select(h => h.Reference));
            Assert.Equal(seeded.PurchaseId, byReference[1].ReversesEntryId);

            var onChecking = await search.HandleAsync(new JournalSearch(null, null, null, null, null, AccountId: seeded.Checking.Id));
            Assert.Contains(onChecking, h => h.EntryId == seeded.PurchaseId);
            Assert.All(onChecking, h => Assert.Contains(h.Lines, l => l.AccountId == seeded.Checking.Id));
            Assert.Empty(await search.HandleAsync(new JournalSearch(null, null, null, null, null, AccountId: Guid.NewGuid())));

            var byMemo = await search.HandleAsync(new JournalSearch(null, null, null, "NOTE", null));
            var note = Assert.Single(byMemo);
            Assert.Equal(seeded.NoteId, note.EntryId);
            Assert.Null(note.Reference);

            var byAmount = await search.HandleAsync(new JournalSearch(null, null, 40m, null, null));
            Assert.Equal(new[] { seeded.PurchaseId, seeded.ReversalId }, byAmount.Select(h => h.EntryId));
            var bySignedAmount = await search.HandleAsync(new JournalSearch(null, null, -40m, null, null));
            Assert.Equal(byAmount.Select(h => h.EntryId), bySignedAmount.Select(h => h.EntryId));

            Assert.Empty(await search.HandleAsync(new JournalSearch(null, null, 40.01m, null, null)));
            Assert.Empty(await search.HandleAsync(new JournalSearch(null, null, 7m, null, null)));

            var byDate = await search.HandleAsync(new JournalSearch(June20, June30, null, null, null));
            Assert.Equal(seeded.NoteId, Assert.Single(byDate).EntryId);

            Assert.Empty(await search.HandleAsync(new JournalSearch(June20, June20, null, null, "CHK-1042")));
            Assert.Empty(await search.HandleAsync(new JournalSearch(null, null, null, null, seeded.PurchaseId.ToString())));
        }

        SqliteConnection.ClearAllPools();
        await using var app = await HostAsync(keys);
        var client = app.GetTestClient();
        var response = await client.GetAsync("/api/ledger/entries/search?reference=CHK-1042");
        response.EnsureSuccessStatusCode();
        var hits = await response.Content.ReadFromJsonAsync<List<EntrySearchHit>>();
        Assert.NotNull(hits);
        Assert.Equal(new[] { seeded.PurchaseId, seeded.ReversalId }, hits!.Select(h => h.EntryId));
    }

    private async Task<Seeded> SeedAsync(TestBooksKeyStore keys)
    {
        using var provider = Provider(keys);
        using var scope = new Scope(provider);
        var (period, expense, checking, equity) = await AccountsAsync(scope.Db);
        var (create, post, reverse) = Uses(scope.Db);

        var opening = await create.HandleAsync(Entry(period, checking, equity, 100m, January, "Fake opening", "OB-1"));
        await post.HandleAsync(new PostEntryCommand(opening, "local"));

        var purchase = await create.HandleAsync(Entry(period, expense, checking, 40m, June15, "Fake Vendor 1 purchase", "CHK-1042"));
        await post.HandleAsync(new PostEntryCommand(purchase, "local"));
        var reversal = await reverse.HandleAsync(new ReverseEntryCommand(purchase, June16, "Fake reversal", "local"));

        var note = await create.HandleAsync(Entry(period, expense, checking, 18m, June20, "CHK-1042 note", null));
        await post.HandleAsync(new PostEntryCommand(note, "local"));

        var draft = await create.HandleAsync(Entry(period, expense, checking, 7m, June21, "Fake draft", "DRAFT-1"));

        return new Seeded(checking, purchase, reversal, note, draft);
    }

    private static CreateDraftEntryCommand Entry(
        Period period, Account debit, Account credit, decimal amount, DateOnly date, string memo, string? reference)
        => new(date, memo, period.Id,
            new List<DraftPostingLine>
            {
                new(debit.Id, amount, null),
                new(credit.Id, -amount, null),
            }, "local", reference);

    private static async Task<(Period Period, Account Expense, Account Checking, Account Equity)> AccountsAsync(OfflineCPADbContext db)
    {
        var period = LedgerTestData.YearPeriod();
        var expense = LedgerTestData.Expense();
        var checking = LedgerTestData.Checking();
        var equity = LedgerTestData.Equity();
        db.AddRange(period, expense, checking, equity);
        await db.SaveChangesAsync();
        return (period, expense, checking, equity);
    }

    private static (CreateDraftEntry Create, PostEntry Post, ReverseEntry Reverse) Uses(OfflineCPADbContext db)
    {
        var store = new EfLedgerStore(db);
        var clock = new FakeClock();
        var masker = new MaskingPiiMasker();
        var dispatcher = new DomainEventDispatcher(store);
        return (
            new CreateDraftEntry(store, clock, masker, dispatcher),
            new PostEntry(store, clock, masker, dispatcher),
            new ReverseEntry(store, clock, masker, dispatcher));
    }

    private async Task<WebApplication> HostAsync(TestBooksKeyStore keys)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddEncryptedSqliteStore(DatabasePath, keys);
        builder.Services.AddScoped<ILedgerStore, EfLedgerStore>();
        builder.Services.AddSingleton<IPiiMasker, MaskingPiiMasker>();
        builder.Services.AddSingleton<IClock, FakeClock>();
        builder.Services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        builder.Services.AddScoped<CreateDraftEntry>();
        builder.Services.AddScoped<PostEntry>();
        builder.Services.AddScoped<ReverseEntry>();
        builder.Services.AddScoped<Application.Reconciliation.ReconcileAccount>();
        builder.Services.AddScoped<LockPeriod>();
        builder.Services.AddScoped<CloseYear>();
        builder.Services.AddScoped<ReopenPeriod>();
        builder.Services.AddScoped<ReopenYear>();
        builder.Services.AddScoped<ListPeriods>();
        builder.Services.AddScoped<GetAuditLog>();
        builder.Services.AddScoped<IImportStore, EfImportStore>();
        builder.Services.AddScoped<Application.Papers.Ports.IPaperStore, Infrastructure.Papers.Templates.EfPaperStore>();
        builder.Services.AddScoped<GetAccountBalances>();
        builder.Services.AddScoped<GetChartAccounts>();
        var app = builder.Build();
        app.MapLedgerEndpoints();
        await app.StartAsync();
        return app;
    }

    private sealed record Seeded(Account Checking, Guid PurchaseId, Guid ReversalId, Guid NoteId, Guid DraftId);
}
