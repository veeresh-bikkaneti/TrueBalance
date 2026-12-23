using Application.Charts;
using Application.Interfaces;
using Application.Reports;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Papers.Templates;
using Infrastructure.Vendors;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// TD-080: the receipts index lists every entry with a kept receipt linked, not only the
/// entries an expense created. A kept receipt reaches an entry through the entry the expense
/// posted, the posted entry the expense matched, or the staged row it matched once that row posts.
/// </summary>
public class ReceiptsIndexTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task A_kept_receipt_matched_to_an_entry_that_did_not_come_from_an_expense_is_listed()
    {
        using var books = new Books();
        await books.Run(async db =>
        {
            var period = Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            var checking = Account("1000", "Fake Checking", AccountType.Asset);
            var expenseAccount = Account("5000", "Fake Expense", AccountType.Expense);
            db.AddRange(period, checking, expenseAccount);
            await db.SaveChangesAsync();

            var ledger = new EfLedgerStore(db);
            // The card line was posted straight to the ledger; no expense created it.
            var cardEntryId = await PostAsync(ledger, period, new DateOnly(2026, 3, 5), (expenseAccount, 30m), (checking, -30m));

            var paperId = Guid.NewGuid();
            var expense = ExpenseRecord.Stage(new DateOnly(2026, 3, 5), "Fake Shop", 30m, "Fake supplies",
                PaidWith.BusinessCard, receiptKept: true, sourcePaperId: null, Now);
            expense.AttachReceipt(paperId);
            expense.AttachToEntry(cardEntryId);
            await new EfExpenseStore(db).AddAsync(expense);

            var report = await ReceiptsIndexAsync(db, ledger, new ReportQuery(ReportKind.ReceiptsIndex, 2026));
            var row = Assert.Single(report.Rows, r => r[1] == "expense");
            Assert.Equal(paperId.ToString(), row[0]);
            Assert.Equal(nameof(ExpenseStatus.Matched), row[2]);
            Assert.Equal(cardEntryId.ToString(), row[6]);
            Assert.Equal("yes", row[7]);
        });
    }

    [Fact]
    public async Task A_kept_receipt_on_a_matched_staged_row_is_listed_once_the_row_posts()
    {
        using var books = new Books();
        await books.Run(async db =>
        {
            var period = Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            var checking = Account("1000", "Fake Checking", AccountType.Asset);
            var expenseAccount = Account("5000", "Fake Expense", AccountType.Expense);
            db.AddRange(period, checking, expenseAccount);
            await db.SaveChangesAsync();

            var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", new DateTime(2026, 3, 12, 15, 0, 0, DateTimeKind.Utc));
            batch.MarkStaged();
            var row = StagedRow.Stage(batch, checking.Id, 1, new DateOnly(2026, 3, 12), "Fake row", -30m, null, false);
            db.ImportBatches.Add(batch);
            db.StagedRows.Add(row);
            await db.SaveChangesAsync();

            var paperId = Guid.NewGuid();
            var expense = ExpenseRecord.Stage(new DateOnly(2026, 3, 12), "Fake Shop", 30m, "Fake supplies",
                PaidWith.BusinessCard, receiptKept: true, sourcePaperId: null, Now);
            expense.AttachReceipt(paperId);
            expense.AttachToStagedRow(row.Id);
            await new EfExpenseStore(db).AddAsync(expense);

            var ledger = new EfLedgerStore(db);
            // The row still waits in Sort and post, so no entry carries the receipt yet.
            var waiting = await ReceiptsIndexAsync(db, ledger, new ReportQuery(ReportKind.ReceiptsIndex, 2026));
            Assert.DoesNotContain(waiting.Rows, r => r[1] == "expense");

            // The row posts as its own entry; the kept receipt now links to that entry.
            var postedEntryId = await PostAsync(ledger, period, new DateOnly(2026, 3, 12), (checking, -30m), (expenseAccount, 30m));
            row.MarkPosted(postedEntryId, expenseAccount.Id, Now);
            await db.SaveChangesAsync();

            var report = await ReceiptsIndexAsync(db, ledger, new ReportQuery(ReportKind.ReceiptsIndex, 2026));
            var expenseRow = Assert.Single(report.Rows, r => r[1] == "expense");
            Assert.Equal(paperId.ToString(), expenseRow[0]);
            Assert.Equal(postedEntryId.ToString(), expenseRow[6]);
            Assert.Equal("yes", expenseRow[7]);
        });
    }

    [Fact]
    public async Task Posted_expenses_keep_their_rows_and_unlinked_or_unkept_matches_stay_out()
    {
        using var books = new Books();
        await books.Run(async db =>
        {
            var period = Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            var checking = Account("1000", "Fake Checking", AccountType.Asset);
            var expenseAccount = Account("5000", "Fake Expense", AccountType.Expense);
            db.AddRange(period, checking, expenseAccount);
            await db.SaveChangesAsync();

            var ledger = new EfLedgerStore(db);
            var postedEntryId = await PostAsync(ledger, period, new DateOnly(2026, 2, 10), (expenseAccount, 40m), (checking, -40m));
            var matchedEntryId = await PostAsync(ledger, period, new DateOnly(2026, 3, 5), (expenseAccount, 30m), (checking, -30m));

            var expenses = new EfExpenseStore(db);
            // An expense that became an entry stays listed even with no receipt on file.
            var posted = ExpenseRecord.Stage(new DateOnly(2026, 2, 10), "Fake Shop", 40m, "Fake supplies",
                PaidWith.Cash, receiptKept: false, sourcePaperId: null, Now);
            posted.MarkPosted(postedEntryId);
            await expenses.AddAsync(posted);

            // A match with no kept receipt is not a receipts row.
            var matchedNoReceipt = ExpenseRecord.Stage(new DateOnly(2026, 3, 5), "Fake Shop", 30m, "Fake supplies",
                PaidWith.BusinessCard, receiptKept: false, sourcePaperId: null, Now);
            matchedNoReceipt.AttachToEntry(matchedEntryId);
            await expenses.AddAsync(matchedNoReceipt);

            // A kept receipt with no entry linked yet has no entry row to list.
            var unlinked = ExpenseRecord.Stage(new DateOnly(2026, 4, 1), "Fake Shop", 12m, "Fake supplies",
                PaidWith.Cash, receiptKept: true, sourcePaperId: null, Now);
            await expenses.AddAsync(unlinked);

            var report = await ReceiptsIndexAsync(db, ledger, new ReportQuery(ReportKind.ReceiptsIndex, 2026));
            var expenseRows = report.Rows.Where(r => r[1] == "expense").ToList();
            var postedRow = Assert.Single(expenseRows);
            Assert.Equal(postedEntryId.ToString(), postedRow[6]);
            Assert.Equal("no", postedRow[7]);
        });
    }

    private static async Task<ReportData> ReceiptsIndexAsync(OfflineCPADbContext db, EfLedgerStore ledger, ReportQuery query)
    {
        var maps = new FakeTaxMaps();
        var build = new BuildReport(ledger, new EfImportStore(db), new EfBookSettingsStore(db), maps, new MaskingPiiMasker(),
            new EfMileageLogStore(db), new EfExpenseStore(db),
            new Get1099Summary(new EfVendorStore(db), ledger, new EfVendorPaymentStore(db), maps), new EfPaperStore(db));
        return (await build.HandleAsync(query)).Report;
    }

    private static Account Account(string code, string name, AccountType type) =>
        new() { Code = code, Name = name, Type = type };

    private static async Task<Guid> PostAsync(EfLedgerStore store, Period period, DateOnly date, params (Account Account, decimal Amount)[] lines)
    {
        var entry = JournalEntry.CreateDraft(date, "Fake card line", period,
            lines.Select(l => Posting.Create(l.Account.Id, l.Amount)).ToList(), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
        await store.SaveChangesAsync();
        return entry.Id;
    }

    private sealed class Books : SqliteStoreTestBase
    {
        public async Task Run(Func<OfflineCPADbContext, Task> body)
        {
            using var provider = Provider();
            using var scope = new Scope(provider);
            await body(scope.Db);
        }
    }

    private sealed class FakeTaxMaps : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(
            chart, taxYear,
            new List<string> { "1120S-20" },
            new HashSet<string> { "1120S-20" },
            new Dictionary<string, string> { ["5000"] = "1120S-20" },
            new Dictionary<string, string> { ["1120S-20"] = "Line 20" });

        public int LatestYear(string chart) => 2026;

        public IReadOnlyList<int> YearsFor(string chart) => [2026];

        public decimal Form1099Threshold(int taxYear) => 25m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 25m;
            sourceUrl = "https://www.irs.gov/pub/irs-pdf/i1099mec.pdf";
            return taxYear == 2026;
        }
    }
}
