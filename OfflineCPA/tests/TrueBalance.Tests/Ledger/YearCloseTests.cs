using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Interfaces;
using Application.Ledger;
using Backend.Endpoints;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Ledger;

/// <summary>Calendar-year close and typed reopen, on the encrypted SQLite store. Fake rows only.</summary>
public sealed class YearCloseTests : IDisposable
{
    private static readonly DateTime CloseAt = new(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime JanuaryLockedAt = new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Directory.CreateTempSubdirectory("tb-year-close-").FullName;
    private readonly List<WebApplication> _apps = new();

    public void Dispose()
    {
        foreach (var app in _apps)
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Close_locks_each_open_month_and_leaves_an_already_locked_month_and_its_posted_entry_alone()
    {
        var app = await StartAsync(db =>
        {
            var periods = AddMonths(db, 2026);
            var (checking, expense) = AddAccounts(db);
            periods[0].Lock(JanuaryLockedAt);
            db.JournalEntries.Add(Posted(periods[5], checking, expense, 40m));
            return Task.CompletedTask;
        });
        var client = app.GetTestClient();

        var first = await client.PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var body = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2026, body.GetProperty("year").GetInt32());
        Assert.Equal(11, body.GetProperty("periodsLocked").GetInt32());
        Assert.Equal(0, body.GetProperty("unpostedStagedRows").GetInt32());

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            var periods = await db.Periods.OrderBy(p => p.StartDate).ToListAsync();
            Assert.Equal(12, periods.Count);
            Assert.All(periods, p => Assert.True(p.IsLocked));
            Assert.Equal(JanuaryLockedAt, periods[0].LockedAtUtc);
            Assert.All(periods.Skip(1), p => Assert.Equal(CloseAt, p.LockedAtUtc));
            var entry = await db.JournalEntries.Include(e => e.Postings).SingleAsync();
            Assert.Equal(JournalEntryStatus.Posted, entry.Status);
            Assert.Equal(new[] { -40m, 40m }, entry.Postings.Select(p => p.Amount).OrderBy(a => a).ToArray());
            Assert.Equal(11, await db.LedgerAuditRecords.CountAsync(r => r.Action == LedgerAction.PeriodLocked));
        }

        var second = await client.PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(0, (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("periodsLocked").GetInt32());
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            Assert.Equal(JanuaryLockedAt, (await db.Periods.OrderBy(p => p.StartDate).FirstAsync()).LockedAtUtc);
            Assert.Equal(11, await db.LedgerAuditRecords.CountAsync(r => r.Action == LedgerAction.PeriodLocked));
        }
    }

    [Fact]
    public async Task Close_returns_400_when_debits_do_not_equal_credits_and_locks_nothing_new()
    {
        var app = await StartAsync(async db =>
        {
            var periods = AddMonths(db, 2026);
            var (_, expense) = AddAccounts(db);
            periods[0].Lock(JanuaryLockedAt);
            var draft = JournalEntry.CreateDraft(
                new DateOnly(2026, 6, 15), "Fake unbalanced row", periods[5],
                new[] { Posting.Create(expense.Id, 10m) }, CloseAt);
            db.JournalEntries.Add(draft);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE JournalEntries SET Status = {1} WHERE Id = {draft.Id}");
            db.ChangeTracker.Clear();
        });

        var response = await app.GetTestClient().PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        var periods = await db.Periods.OrderBy(p => p.StartDate).ToListAsync();
        Assert.True(periods[0].IsLocked);
        Assert.Equal(JanuaryLockedAt, periods[0].LockedAtUtc);
        Assert.All(periods.Skip(1), p => Assert.False(p.IsLocked));
        Assert.Empty(await db.LedgerAuditRecords.Where(r => r.Action == LedgerAction.PeriodLocked).ToListAsync());
        Assert.Equal(10m, (await db.Postings.SingleAsync()).Amount);
    }

    [Fact]
    public async Task Close_counts_unposted_staged_rows_and_does_not_post_them()
    {
        var app = await StartAsync(db =>
        {
            var periods = AddMonths(db, 2026);
            var (checking, expense) = AddAccounts(db);
            db.JournalEntries.Add(Posted(periods[5], checking, expense, 40m));
            var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", CloseAt);
            batch.MarkStaged();
            var pending = StagedRow.Stage(batch, checking.Id, 1, new DateOnly(2026, 12, 28), "Fake row one", 48m, null, false);
            var duplicate = StagedRow.Stage(batch, checking.Id, 2, new DateOnly(2026, 12, 29), "Fake row two", 24.16m, null, false);
            duplicate.FlagDuplicate();
            var posted = StagedRow.Stage(batch, checking.Id, 3, new DateOnly(2026, 12, 1), "Fake row posted", 5m, null, false);
            posted.MarkPosted(Guid.NewGuid(), expense.Id, CloseAt);
            var discarded = StagedRow.Stage(batch, checking.Id, 4, new DateOnly(2026, 12, 2), "Fake row discarded", 1m, null, false);
            discarded.Discard();
            db.ImportBatches.Add(batch);
            db.StagedRows.AddRange(pending, duplicate, posted, discarded);
            return Task.CompletedTask;
        });

        var response = await app.GetTestClient().PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(12, body.GetProperty("periodsLocked").GetInt32());
        Assert.Equal(2, body.GetProperty("unpostedStagedRows").GetInt32());

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        Assert.Equal(1, await db.JournalEntries.CountAsync());
        var rows = await db.StagedRows.OrderBy(r => r.RowNumber).ToListAsync();
        Assert.Equal(
            new[] { StagedRowStatus.Pending, StagedRowStatus.Duplicate, StagedRowStatus.Posted, StagedRowStatus.Discarded },
            rows.Select(r => r.Status).ToArray());
        Assert.Null(rows[0].JournalEntryId);
        Assert.Null(rows[1].JournalEntryId);
        Assert.NotNull(rows[2].JournalEntryId);
    }

    [Fact]
    public async Task Reopen_returns_409_until_the_caller_types_unlock_plus_the_period_name()
    {
        Guid juneId = Guid.Empty;
        string juneName = "";
        var app = await StartAsync(db =>
        {
            var periods = AddMonths(db, 2026);
            var (checking, expense) = AddAccounts(db);
            db.JournalEntries.Add(Posted(periods[5], checking, expense, 40m));
            juneId = periods[5].Id;
            juneName = periods[5].Name;
            return Task.CompletedTask;
        });
        var client = app.GetTestClient();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/ledger/years/2026/close", null)).StatusCode);

        var wrong = await client.PostAsJsonAsync($"/api/ledger/periods/{juneId}/reopen", new { confirmation = "UNLOCK Wrong Name" });
        Assert.Equal(HttpStatusCode.Conflict, wrong.StatusCode);
        var lower = await client.PostAsJsonAsync($"/api/ledger/periods/{juneId}/reopen", new { confirmation = "unlock " + juneName });
        Assert.Equal(HttpStatusCode.Conflict, lower.StatusCode);
        var spaced = await client.PostAsJsonAsync($"/api/ledger/periods/{juneId}/reopen", new { confirmation = ReopenPeriod.PhraseFor(juneName) + " " });
        Assert.Equal(HttpStatusCode.Conflict, spaced.StatusCode);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            var june = await db.Periods.SingleAsync(p => p.Id == juneId);
            Assert.True(june.IsLocked);
            Assert.Equal(CloseAt, june.LockedAtUtc);
            Assert.Equal(JournalEntryStatus.Posted, (await db.JournalEntries.SingleAsync()).Status);
        }

        var silent = await client.PostAsJsonAsync(
            $"/api/ledger/periods/{juneId}/reopen", new { confirmation = ReopenPeriod.PhraseFor(juneName), reason = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, silent.StatusCode);
        var opened = await client.PostAsJsonAsync(
            $"/api/ledger/periods/{juneId}/reopen", new { confirmation = ReopenPeriod.PhraseFor(juneName), reason = "Late bill for account 123-45-6789" });
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);

        var history = await client.GetStringAsync("/api/ledger/audit");
        Assert.Contains("period reopened: Late bill", history, StringComparison.Ordinal);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            var june = await db.Periods.SingleAsync(p => p.Id == juneId);
            var why = (await db.LedgerAuditRecords.SingleAsync(r => r.Action == LedgerAction.PeriodReopened)).Details;
            Assert.StartsWith("period reopened: Late bill", why, StringComparison.Ordinal);
            Assert.DoesNotContain("123-45-6789", why, StringComparison.Ordinal);
            Assert.False(june.IsLocked);
            Assert.Null(june.LockedAtUtc);
            var entry = await db.JournalEntries.Include(e => e.Postings).SingleAsync();
            Assert.Equal(JournalEntryStatus.Posted, entry.Status);
            Assert.Equal(new[] { -40m, 40m }, entry.Postings.Select(p => p.Amount).OrderBy(a => a).ToArray());
            Assert.Equal(11, await db.Periods.CountAsync(p => p.IsLocked));
            Assert.Equal(1, await db.LedgerAuditRecords.CountAsync(r => r.Action == LedgerAction.PeriodReopened && r.PeriodId == juneId));
        }
    }

    [Fact]
    public async Task Periods_and_audit_reads_use_the_store_and_mask_details()
    {
        var app = await StartAsync(db =>
        {
            AddMonths(db, 2026);
            db.LedgerAuditRecords.Add(LedgerAuditRecord.For(
                LedgerAction.Posted, LedgerAction.Posted.ToEventName(), "local", CloseAt,
                details: $"Payroll SSN {FakePii.SsnFormatted}"));
            return Task.CompletedTask;
        });

        var client = app.GetTestClient();
        var periods = await client.GetAsync("/api/ledger/periods");
        Assert.Equal(HttpStatusCode.OK, periods.StatusCode);
        Assert.Contains("January 2026", await periods.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var audit = await client.GetAsync("/api/ledger/audit");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var body = await audit.Content.ReadAsStringAsync();
        Assert.Contains("Posted", body, StringComparison.Ordinal);
        Assert.DoesNotContain(FakePii.SsnFormatted, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Close_on_a_fresh_database_creates_all_twelve_months_and_locks_them()
    {
        var app = await StartAsync(db =>
        {
            AddAccounts(db);
            return Task.CompletedTask;
        });

        var response = await app.GetTestClient().PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(12, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("periodsLocked").GetInt32());

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        var periods = await db.Periods.OrderBy(p => p.StartDate).ToListAsync();
        Assert.Equal(12, periods.Count);
        Assert.Equal(Enumerable.Range(1, 12).Select(m => new DateOnly(2026, m, 1)), periods.Select(p => p.StartDate));
        Assert.All(periods, p => Assert.Equal(CloseAt, p.LockedAtUtc));
        Assert.Equal(12, await db.LedgerAuditRecords.CountAsync(r => r.Action == LedgerAction.PeriodLocked));
    }

    [Fact]
    public async Task Close_creates_only_the_month_that_has_no_period()
    {
        var app = await StartAsync(db =>
        {
            var periods = AddMonths(db, 2026);
            db.Periods.Remove(periods[11]);
            AddAccounts(db);
            return Task.CompletedTask;
        });

        var response = await app.GetTestClient().PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        var periods = await db.Periods.OrderBy(p => p.StartDate).ToListAsync();
        Assert.Equal(12, periods.Count);
        Assert.Equal(new DateOnly(2026, 12, 1), periods[^1].StartDate);
        Assert.All(periods, p => Assert.True(p.IsLocked));
    }

    [Fact]
    public async Task A_refused_close_creates_no_periods()
    {
        var app = await StartAsync(async db =>
        {
            var periods = AddMonths(db, 2026);
            db.Periods.Remove(periods[11]);
            var (_, expense) = AddAccounts(db);
            var draft = JournalEntry.CreateDraft(
                new DateOnly(2026, 6, 15), "Fake unbalanced row", periods[5],
                new[] { Posting.Create(expense.Id, 10m) }, CloseAt);
            db.JournalEntries.Add(draft);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE JournalEntries SET Status = {1} WHERE Id = {draft.Id}");
            db.ChangeTracker.Clear();
        });

        var response = await app.GetTestClient().PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        Assert.Equal(11, await db.Periods.CountAsync());
    }

    [Fact]
    public async Task Reopen_year_with_the_exact_phrase_reopens_every_locked_month_and_audits_each_reopen()
    {
        var app = await StartAsync(db =>
        {
            AddMonths(db, 2026);
            // A locked month of another year must stay locked.
            AddMonths(db, 2027)[0].Lock(JanuaryLockedAt);
            return Task.CompletedTask;
        });
        var client = app.GetTestClient();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/ledger/years/2026/close", null)).StatusCode);

        var response = await client.PostAsJsonAsync("/api/ledger/years/2026/reopen", new { phrase = "UNLOCK 2026", reason = "CPA adjustment" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(12, body.GetProperty("reopened").GetInt32());

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        var periods = await db.Periods.OrderBy(p => p.StartDate).ToListAsync();
        Assert.All(periods.Where(p => p.StartDate.Year == 2026), p => Assert.False(p.IsLocked));
        // The locked month of the other year was not touched.
        Assert.True(periods.Single(p => p.StartDate == new DateOnly(2027, 1, 1)).IsLocked);
        // Each reopen went through ReopenPeriod, so each wrote its own PeriodReopened row.
        var reopened = await db.LedgerAuditRecords.Where(r => r.Action == LedgerAction.PeriodReopened).ToListAsync();
        Assert.Equal(12, reopened.Count);
        Assert.Equal(12, reopened.Select(r => r.PeriodId).Distinct().Count());
        var yearIds = periods.Where(p => p.StartDate.Year == 2026).Select(p => p.Id).ToHashSet();
        Assert.All(reopened, r => Assert.True(r.PeriodId is { } id && yearIds.Contains(id)));
    }

    [Fact]
    public async Task Reopen_year_refuses_any_phrase_but_the_exact_one_and_reopens_nothing()
    {
        var app = await StartAsync(db =>
        {
            AddMonths(db, 2026);
            return Task.CompletedTask;
        });
        var client = app.GetTestClient();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/ledger/years/2026/close", null)).StatusCode);

        foreach (var phrase in new[]
                 {
                     "UNLOCK 202", "UNLOCK 20260", "UNLOCK 2026 ", "unlock 2026",
                     "UNLOCK June 2026", "UNLOCK 2027", ""
                 })
        {
            var refused = await client.PostAsJsonAsync("/api/ledger/years/2026/reopen", new { phrase });
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        }

        var wrong = await client.PostAsJsonAsync("/api/ledger/years/2026/reopen", new { phrase = "UNLOCK 2027" });
        var error = (await wrong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString();
        Assert.Contains("UNLOCK", error);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        Assert.All(await db.Periods.ToListAsync(), p => Assert.True(p.IsLocked));
        Assert.Equal(0, await db.LedgerAuditRecords.CountAsync(r => r.Action == LedgerAction.PeriodReopened));
    }

    [Fact]
    public async Task Reopen_year_with_no_locked_periods_answers_zero()
    {
        var app = await StartAsync(db =>
        {
            AddMonths(db, 2026);
            return Task.CompletedTask;
        });

        var response = await app.GetTestClient().PostAsJsonAsync("/api/ledger/years/2026/reopen", new { phrase = "UNLOCK 2026" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reopened").GetInt32());
    }

    [Fact]
    public async Task Close_refuses_while_an_unimported_paper_sits_in_the_inbox_and_names_it()
    {
        // BG-154: the inbox gates the lock. One paper still waiting, one already imported.
        var app = await StartAsync(db =>
        {
            AddMonths(db, 2026);
            AddAccounts(db);
            db.PaperRecords.Add(new PaperRecord
            {
                Id = Guid.NewGuid(), FileName = "fake-statement.csv", Format = PaperFormat.Csv,
                Status = "Needs you", ReadyStage = PaperStageState.NeedsYou, CreatedUtc = CloseAt,
            });
            db.PaperRecords.Add(new PaperRecord
            {
                Id = Guid.NewGuid(), FileName = "fake-receipt.pdf", Format = PaperFormat.Pdf,
                Status = "Ready", ReadyStage = PaperStageState.Done, CreatedUtc = CloseAt,
            });
            return Task.CompletedTask;
        });
        var client = app.GetTestClient();

        var refused = await client.PostAsync("/api/ledger/years/2026/close", null);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var error = (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString()!;
        Assert.Contains("fake-statement.csv", error);
        Assert.DoesNotContain("fake-receipt.pdf", error);

        // Nothing was locked and no period was staged by the refused close.
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            Assert.All(await db.Periods.ToListAsync(), p => Assert.False(p.IsLocked));
            Assert.Equal(0, await db.LedgerAuditRecords.CountAsync(r => r.Action == LedgerAction.PeriodLocked));
        }

        // Every unimported paper left out on purpose: the screen sends AllowUnimportedPapers.
        var allowed = await client.PostAsJsonAsync("/api/ledger/years/2026/close", new { allowUnimportedPapers = true });
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(12, (await allowed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("periodsLocked").GetInt32());
    }

    private async Task<WebApplication> StartAsync(Func<OfflineCPADbContext, Task> seed)
    {
        var dbPath = Path.Combine(_root, Guid.NewGuid().ToString("N"), "truebalance.db");
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddEncryptedSqliteStore(dbPath, new TestBooksKeyStore());
        builder.Services.AddScoped<ILedgerStore, EfLedgerStore>();
        builder.Services.AddScoped<IImportStore, EfImportStore>();
        builder.Services.AddScoped<Application.Papers.Ports.IPaperStore, Infrastructure.Papers.Templates.EfPaperStore>();
        builder.Services.AddSingleton<IClock>(new FakeClock(CloseAt));
        builder.Services.AddSingleton<IPiiMasker, MaskingPiiMasker>();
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
        builder.Services.AddScoped<GetAccountBalances>();
        builder.Services.AddScoped<GetChartAccounts>();

        await using (var seedProvider = builder.Services.BuildServiceProvider())
        await using (var scope = seedProvider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            await seed(db);
            await db.SaveChangesAsync();
        }

        SqliteConnection.ClearAllPools();
        var app = builder.Build();
        app.MapLedgerEndpoints();
        await app.StartAsync();
        _apps.Add(app);
        return app;
    }

    private static List<Period> AddMonths(OfflineCPADbContext db, int year)
    {
        var periods = new List<Period>();
        for (var month = 1; month <= 12; month++)
        {
            var start = new DateOnly(year, month, 1);
            var end = start.AddMonths(1).AddDays(-1);
            periods.Add(Period.Create(start.ToString("MMMM yyyy", CultureInfo.InvariantCulture), start, end));
        }

        db.Periods.AddRange(periods);
        return periods;
    }

    private static (Account Checking, Account Expense) AddAccounts(OfflineCPADbContext db)
    {
        var checking = LedgerTestData.Checking();
        var expense = LedgerTestData.Expense();
        db.Accounts.AddRange(checking, expense);
        return (checking, expense);
    }

    private static JournalEntry Posted(Period period, Account checking, Account expense, decimal amount)
    {
        var entry = JournalEntry.CreateDraft(
            new DateOnly(2026, 6, 15), "Fake Vendor 1 purchase", period,
            new[] { Posting.Create(expense.Id, amount), Posting.Create(checking.Id, -amount) }, CloseAt);
        entry.Post(period, CloseAt);
        return entry;
    }
}
