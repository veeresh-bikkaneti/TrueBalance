using Application.Expenses;
using Application.Ledger;
using Application.Vendors;

using Domain.Entities;
using Domain.Enums;

using Infrastructure.Data;
using Infrastructure.Services;
using Infrastructure.Vendors;

using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Sqlite;

using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Vendors;

/// <summary>
/// Fix 1 against the real encrypted SQLite store (not only the in-memory one):
/// posting a matched expense with a vendor saves the link to the matched entry in
/// one save, and posting it again when the entry is already linked conflicts and
/// changes nothing.
/// </summary>
public sealed class MatchedLinkSaveTests : SqliteStoreTestBase
{
    private (Guid ExpenseId, Guid EntryId, Guid VendorId) SeedMatchedExpense(TestBooksKeyStore keys, bool alreadyLinked)
    {
        using var provider = Provider(keys);
        using var scope = new Scope(provider);
        var db = scope.Db;

        var period = YearPeriod();
        var checking = Checking();
        var expense = Expense();
        var vendor = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 7", Issue1099 = true };
        db.AddRange(period, checking, expense, vendor);

        var entry = PostedEntry(period, 60m);
        db.Add(entry);

        var matched = ExpenseRecord.Stage(Day, "Fake Vendor 7", 60m, "Fake purpose", PaidWith.BusinessCard, false, null, Now);
        matched.AttachToEntry(entry.Id);
        db.Add(matched);

        if (alreadyLinked)
        {
            db.Add(VendorPayment.Create(vendor.Id, entry.Id, PaidBy.NotKnown, Now));
        }

        db.SaveChanges();
        return (matched.Id, entry.Id, vendor.Id);
    }

    private static PostExpense Poster(OfflineCPADbContext db)
    {
        var ledger = new EfLedgerStore(db);
        return new PostExpense(new EfExpenseStore(db), ledger, new SystemClock(), new MaskingPiiMasker(),
            new EfVendorPaymentStore(db), new DomainEventDispatcher(ledger), new EfVendorStore(db), new Infrastructure.Data.EfImportStore(db));
    }

    [Fact]
    public async Task Posting_a_matched_expense_with_a_vendor_leaves_one_saved_link_to_the_matched_entry()
    {
        var keys = new TestBooksKeyStore();
        var (expenseId, entryId, vendorId) = SeedMatchedExpense(keys, alreadyLinked: false);

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var result = await Poster(scope.Db).HandleAsync(expenseId, default, vendorId);
            Assert.False(result.Posted);
        }

        // A fresh open reads the saved link and its audit row from the encrypted file.
        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            var link = db.VendorPayments.SingleOrDefault(p => p.LedgerEntryId == entryId);
            Assert.NotNull(link);
            Assert.Equal(vendorId, link!.VendorId);
            Assert.Equal(PaidBy.Card, link.PaidBy); // business-card match
            var audit = db.LedgerAuditRecords.SingleOrDefault(r =>
                r.Action == LedgerAction.VendorPaymentLinked && r.JournalEntryId == entryId);
            Assert.NotNull(audit);
            Assert.Equal("vendor payment linked", audit!.Details);
        }
    }

    [Fact]
    public async Task Posting_a_matched_expense_when_the_entry_is_already_linked_conflicts_and_changes_nothing()
    {
        var keys = new TestBooksKeyStore();
        var (expenseId, entryId, vendorId) = SeedMatchedExpense(keys, alreadyLinked: true);

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var conflict = await Assert.ThrowsAsync<VendorPaymentConflictException>(
                () => Poster(scope.Db).HandleAsync(expenseId, default, vendorId));
            Assert.Equal("That payment is already linked to a vendor.", conflict.Message);
        }

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            Assert.Single(db.VendorPayments.Where(p => p.LedgerEntryId == entryId)); // still exactly one link
            Assert.Empty(db.LedgerAuditRecords.Where(r =>
                r.Action == LedgerAction.VendorPaymentLinked && r.JournalEntryId == entryId)); // the conflicted post wrote no audit row
            var expense = db.Expenses.Single(e => e.Id == expenseId);
            Assert.Equal(ExpenseStatus.Matched, expense.Status); // nothing posted
            Assert.Null(expense.PostedEntryId);
        }
    }
}
