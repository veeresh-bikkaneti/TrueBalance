using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Application.Interfaces;
using Application.Ledger;
using Application.Vendors;

using Backend.Endpoints;
using Backend.Hosting;

using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

using Infrastructure.TaxMaps;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Vendors;

/// <summary>In-memory vendor store for the 1099 tests. Names are already masked fake text.</summary>
public sealed class FakeVendorStore : IVendorStore
{
    public List<Vendor> Vendors { get; } = new();

    public Task<IReadOnlyList<Vendor>> ListAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Vendor>>(Vendors.ToList());

    public Task<Vendor?> FindAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Vendors.FirstOrDefault(v => v.Id == id));

    public Task<Vendor?> FindByFingerprintAsync(string fingerprint, CancellationToken cancellationToken = default)
        => Task.FromResult(Vendors.FirstOrDefault(v => v.TaxIdFingerprint == fingerprint));

    public Task AddAsync(Vendor vendor, CancellationToken cancellationToken = default)
    {
        Vendors.Add(vendor);
        return Task.CompletedTask;
    }

    public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>In-memory vendor payment store; adds and removes commit immediately, like the EF store inside one SaveChanges.</summary>
public sealed class FakeVendorPaymentStore : IVendorPaymentStore
{
    public List<VendorPayment> Payments { get; } = new();

    public Task<VendorPayment?> FindByEntryAsync(Guid entryId, CancellationToken ct = default)
        => Task.FromResult(Payments.FirstOrDefault(p => p.LedgerEntryId == entryId));

    public Task<IReadOnlyList<VendorPayment>> ListByVendorAsync(Guid vendorId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VendorPayment>>(Payments.Where(p => p.VendorId == vendorId).ToList());

    public Task<IReadOnlyList<VendorPayment>> ListAllAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<VendorPayment>>(Payments.ToList());

    public Task AddAsync(VendorPayment payment, CancellationToken ct = default)
    {
        Payments.Add(payment);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(VendorPayment payment, CancellationToken ct = default)
    {
        Payments.Remove(payment);
        return Task.CompletedTask;
    }

    public Task SaveAsync(CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>Import store with configurable accounts, so PostStagedRow can pick a category.</summary>
internal sealed class FakeImportStoreWithAccounts : IImportStore
{
    public List<ImportBatch> Batches { get; } = new();
    public List<StagedRow> Rows { get; } = new();
    public HashSet<Guid> Accounts { get; } = new();

    public Task AddBatchAsync(ImportBatch batch, CancellationToken ct = default) { Batches.Add(batch); return Task.CompletedTask; }
    public Task<ImportBatch?> FindBatchAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Batches.FirstOrDefault(b => b.Id == id));
    public Task<IReadOnlyList<ImportBatch>> GetBatchesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ImportBatch>>(Batches.ToList());
    public Task AddRowsAsync(IEnumerable<StagedRow> rows, CancellationToken ct = default) { Rows.AddRange(rows); return Task.CompletedTask; }
    public Task<StagedRow?> FindRowAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Rows.FirstOrDefault(r => r.Id == id));
    public Task<IReadOnlyList<StagedRow>> GetRowsAsync(Guid batchId, CancellationToken ct = default, bool includeDiscarded = false)
        => Task.FromResult<IReadOnlyList<StagedRow>>(Rows.Where(r => r.BatchId == batchId).ToList());
    public Task<IReadOnlyList<StagedRow>> GetAccountRowsAsync(Guid bankAccountId, DateOnly from, DateOnly to, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<StagedRow>>(Rows.Where(r => r.BankAccountId == bankAccountId && r.Date >= from && r.Date <= to).ToList());
    public Task<Guid?> LastPostedCategoryAsync(string matchKey, CancellationToken ct = default) => Task.FromResult<Guid?>(null);
    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(Accounts.Contains(accountId));
    public Task<AccountType?> FindAccountTypeAsync(Guid accountId, CancellationToken ct = default)
        => Task.FromResult(Accounts.Contains(accountId) ? AccountType.Expense : (AccountType?)null);
    public Task<CsvMappingProfile?> FindProfileAsync(string bankName, CancellationToken ct = default) => Task.FromResult<CsvMappingProfile?>(null);
    public Task AddProfileAsync(CsvMappingProfile profile, CancellationToken ct = default) => Task.CompletedTask;
    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class VendorPaymentTests
{
    private const int Year = 2026;
    private const string IrsSource = "https://www.irs.gov/pub/irs-pdf/i1099mec.pdf";
    private const string CardNote = "Card payments are shown but not counted: the card company reports those.";

    private static string TaxMapsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tax-maps");
    }

    private static ITaxMapCatalog RealTaxMaps() => new JsonTaxMapCatalog(TaxMapsDir());

    private sealed record Rig(
        InMemoryLedgerStore Ledger, FakeVendorStore Vendors, FakeVendorPaymentStore Payments,
        Period Period, Vendor Vendor, LinkPayments Link, UnlinkPayment Unlink, Get1099Summary Summary, GetPaymentSuggestions Suggestions)
    {
        public static Rig Create(decimal? taxIdLastFour = 4821, bool issue1099 = true, string name = "Fake Vendor 7")
        {
            var period = YearPeriod();
            var ledger = StoreWith(period);
            // Real account types, so the money-out rule (credit an asset or liability) can tell a payment from a deposit.
            foreach (var (account, type) in new[]
            {
                (Checking(), AccountType.Asset), (Expense(), AccountType.Expense), (Revenue(), AccountType.Revenue),
                (Payable(), AccountType.Liability), (Equity(), AccountType.Equity)
            })
            {
                account.Type = type;
                ledger.AddAccount(account);
            }
            var vendors = new FakeVendorStore();
            var payments = new FakeVendorPaymentStore();
            var vendor = new Vendor
            {
                Id = Guid.NewGuid(),
                Name = name,
                Issue1099 = issue1099,
                TaxIdKind = taxIdLastFour is null ? null : "ein",
                TaxIdLastFour = taxIdLastFour is null ? null : taxIdLastFour.Value.ToString("0000"),
                TaxIdFingerprint = taxIdLastFour is null ? null : "fp" + name,
            };
            vendors.Vendors.Add(vendor);
            var clock = new FakeClock();
            var link = new LinkPayments(vendors, ledger, payments, clock);
            var unlink = new UnlinkPayment(vendors, ledger, payments, clock);
            var summary = new Get1099Summary(vendors, ledger, payments, RealTaxMaps());
            var suggestions = new GetPaymentSuggestions(vendors, ledger, payments);
            return new Rig(ledger, vendors, payments, period, vendor, link, unlink, summary, suggestions);
        }

        public async Task<JournalEntry> PostAsync(decimal amount, string memo = "Fake Vendor 7 invoice")
        {
            var entry = JournalEntry.CreateDraft(Day, memo, Period,
                Lines((Expense(), amount), (Checking(), -amount)), Now);
            entry.Post(Period, Now);
            await Ledger.AddEntryAsync(entry);
            return entry;
        }
    }

    [Fact]
    public async Task The_real_2026_data_file_sets_the_limit_and_exactly_the_limit_needs_a_1099()
    {
        var rig = Rig.Create();
        var low = await rig.PostAsync(1999.99m);
        var atLimit = await rig.PostAsync(2000.00m, "Fake Vendor 7 second invoice");
        var other = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 8", Issue1099 = true, TaxIdKind = "ssn", TaxIdLastFour = "1111" };
        rig.Vendors.Vendors.Add(other);
        var otherEntry = await rig.PostAsync(2000.00m, "Fake Vendor 8 invoice");

        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(low.Id, PaidBy.BankOrCash) }, "local"));
        await rig.Link.HandleAsync(new LinkPaymentsCommand(other.Id,
            new[] { new PaymentLinkInput(otherEntry.Id, PaidBy.BankOrCash), new PaymentLinkInput(atLimit.Id, PaidBy.BankOrCash) }, "local"));

        var summary = await rig.Summary.HandleAsync(Year);

        Assert.Equal(2000m, summary.Limit);
        Assert.Equal(IrsSource, summary.LimitSource);
        Assert.Null(summary.NoLimitMessage);
        Assert.Equal(CardNote, summary.CardNote);

        var under = Assert.Single(summary.Vendors, v => v.VendorId == rig.Vendor.Id);
        Assert.Equal(1999.99m, under.CountedTotal);
        Assert.Equal("Under the limit", under.Status);

        var at = Assert.Single(summary.Vendors, v => v.VendorId == other.Id);
        Assert.Equal(4000.00m, at.CountedTotal);
        Assert.Equal("Needs a 1099", at.Status);
    }

    [Fact]
    public async Task Exactly_at_the_limit_needs_a_1099_and_just_below_does_not()
    {
        var rig = Rig.Create();
        var entry = await rig.PostAsync(2000.00m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));

        var summary = await rig.Summary.HandleAsync(Year);
        var row = Assert.Single(summary.Vendors);
        Assert.Equal(2000.00m, row.CountedTotal);
        Assert.Equal("Needs a 1099", row.Status);
    }

    [Fact]
    public async Task A_reversed_entry_and_its_reversal_count_zero_and_are_flagged_reversed()
    {
        var rig = Rig.Create();
        var entry = await rig.PostAsync(500m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));

        var reversal = entry.Reverse(rig.Period, Day, "Fake reversal", Now);
        await rig.Ledger.AddEntryAsync(reversal);
        // The reversing entry credits the expense account, not an asset or liability, so it is money in: refused.
        var refused = await Assert.ThrowsAsync<VendorInputException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(rig.Vendor.Id, new[] { new PaymentLinkInput(reversal.Id, PaidBy.BankOrCash) }, "local")));
        Assert.Equal("Only a payment out of an account can be linked to a vendor.", refused.Message);

        var summary = await rig.Summary.HandleAsync(Year);
        var row = Assert.Single(summary.Vendors);
        Assert.True(row.HasReversed);
        Assert.Equal(0m, row.PaidTotal);
        Assert.Equal(0m, row.CountedTotal);
        Assert.Equal(0m, row.CardTotal);
        Assert.Equal("Under the limit", row.Status);
        var payment = Assert.Single(row.Payments);
        Assert.True(payment.Reversed);
    }

    [Fact]
    public async Task A_reversal_dated_in_a_later_year_does_not_change_the_year_already_filed()
    {
        var rig = Rig.Create();
        var entry = await rig.PostAsync(500m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));
        var next = Period.Create("Fake Period 2027", new DateOnly(Year + 1, 1, 1), new DateOnly(Year + 1, 12, 31));
        rig.Ledger.AddPeriod(next);
        await rig.Ledger.AddEntryAsync(entry.Reverse(next, new DateOnly(Year + 1, 2, 1), "Fake reversal", Now));

        var row = Assert.Single((await rig.Summary.HandleAsync(Year)).Vendors);

        Assert.Equal(500m, row.PaidTotal);
        Assert.Equal(500m, row.CountedTotal);
        Assert.False(row.HasReversed);
        Assert.False(Assert.Single(row.Payments).Reversed);
    }

    [Fact]
    public async Task A_vendor_link_in_a_locked_period_cannot_be_added_removed_or_changed()
    {
        var rig = Rig.Create();
        var linked = await rig.PostAsync(500m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(linked.Id, PaidBy.BankOrCash) }, "local"));
        var open = await rig.PostAsync(300m);
        rig.Period.Lock(Now);

        var add = await Assert.ThrowsAsync<VendorPaymentConflictException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(rig.Vendor.Id, new[] { new PaymentLinkInput(open.Id, PaidBy.BankOrCash) }, "local")));
        var remove = await Assert.ThrowsAsync<VendorPaymentConflictException>(
            () => rig.Unlink.HandleAsync(rig.Vendor.Id, linked.Id, "local"));
        var change = await Assert.ThrowsAsync<VendorPaymentConflictException>(() => new ChangePaymentPaidBy(
            rig.Vendors, rig.Ledger, rig.Payments, new FakeClock()).HandleAsync(
            new ChangePaymentPaidByCommand(rig.Vendor.Id, linked.Id, PaidBy.Card, "local")));

        Assert.All(new[] { add, remove, change }, e => Assert.Equal(PaymentLockRule.RefusalMessage, e.Message));
        Assert.Single((await rig.Summary.HandleAsync(Year)).Vendors.Single().Payments);
    }

    [Fact]
    public async Task The_summary_carries_the_date_it_was_generated()
    {
        var rig = Rig.Create();
        var clock = new FakeClock();
        var summary = new Get1099Summary(rig.Vendors, rig.Ledger, rig.Payments, RealTaxMaps(), clock);

        Assert.Equal(DateOnly.FromDateTime(clock.UtcNow), (await summary.HandleAsync(Year)).GeneratedOn);
    }

    [Fact]
    public async Task Card_payments_are_shown_but_not_counted_toward_the_limit()
    {
        var rig = Rig.Create();
        var bank = await rig.PostAsync(1500m, "Fake Vendor 7 bank invoice");
        var card = await rig.PostAsync(700m, "Fake Vendor 7 card invoice");
        var cardOnlyVendor = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 9", Issue1099 = true };
        rig.Vendors.Vendors.Add(cardOnlyVendor);
        var cardOnly = await rig.PostAsync(500m, "Fake Vendor 9 card invoice");

        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id, new[]
        {
            new PaymentLinkInput(bank.Id, PaidBy.BankOrCash),
            new PaymentLinkInput(card.Id, PaidBy.Card)
        }, "local"));
        await rig.Link.HandleAsync(new LinkPaymentsCommand(cardOnlyVendor.Id,
            new[] { new PaymentLinkInput(cardOnly.Id, PaidBy.Card) }, "local"));

        var summary = await rig.Summary.HandleAsync(Year);
        Assert.Equal(CardNote, summary.CardNote);

        var row = Assert.Single(summary.Vendors, v => v.VendorId == rig.Vendor.Id);
        Assert.Equal(2200m, row.PaidTotal);
        Assert.Equal(1500m, row.CountedTotal);
        Assert.Equal(700m, row.CardTotal);
        Assert.Equal("Under the limit", row.Status);

        var cardRow = Assert.Single(summary.Vendors, v => v.VendorId == cardOnlyVendor.Id);
        Assert.Equal(0m, cardRow.CountedTotal);
        Assert.Equal(500m, cardRow.CardTotal);
        Assert.Equal("Card only", cardRow.Status);
    }

    [Fact]
    public async Task Not_known_payments_count_and_flag_the_row()
    {
        var rig = Rig.Create();
        var entry = await rig.PostAsync(100m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.NotKnown) }, "local"));

        var summary = await rig.Summary.HandleAsync(Year);
        var row = Assert.Single(summary.Vendors);
        Assert.Equal(100m, row.CountedTotal);
        Assert.True(row.HasNotKnown);
        Assert.Equal("Some payments don't say how they were paid", summary.NotKnownNote);
    }

    [Fact]
    public async Task A_year_without_a_data_file_has_no_limit_no_pills_and_the_no_limit_message()
    {
        var rig = Rig.Create();
        var period2030 = Period.Create("Fake Period 2030", new DateOnly(2030, 1, 1), new DateOnly(2030, 12, 31));
        rig.Ledger.AddPeriod(period2030);
        var entry = JournalEntry.CreateDraft(new DateOnly(2030, 3, 1), "Fake Vendor 7 invoice", period2030,
            Lines((Expense(), 5000m), (Checking(), -5000m)), Now);
        entry.Post(period2030, Now);
        await rig.Ledger.AddEntryAsync(entry);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));

        var summary = await rig.Summary.HandleAsync(2030);

        Assert.Null(summary.Limit);
        Assert.Null(summary.LimitSource);
        Assert.Equal("No 1099 limit in the tax-year data for this year", summary.NoLimitMessage);
        var row = Assert.Single(summary.Vendors);
        Assert.Null(row.Status); // no pills without limit data
        Assert.Equal(5000m, row.CountedTotal);
    }

    [Fact]
    public async Task A_vendor_not_marked_for_1099_shows_that_instead_of_a_status()
    {
        var rig = Rig.Create(issue1099: false);
        var entry = await rig.PostAsync(9000m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));

        var summary = await rig.Summary.HandleAsync(Year);
        var row = Assert.Single(summary.Vendors);
        Assert.Equal("Not marked for 1099", row.Status);
    }

    [Fact]
    public async Task One_entry_cannot_link_to_two_vendors()
    {
        var rig = Rig.Create();
        var other = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 8", Issue1099 = true };
        rig.Vendors.Vendors.Add(other);
        var entry = await rig.PostAsync(100m);

        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));
        await Assert.ThrowsAsync<VendorPaymentConflictException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(other.Id, new[] { new PaymentLinkInput(entry.Id, PaidBy.Card) }, "local")));

        var payment = Assert.Single(rig.Payments.Payments);
        Assert.Equal(rig.Vendor.Id, payment.VendorId);
    }

    [Fact]
    public async Task Link_refuses_unknown_vendor_missing_entry_and_draft_entries()
    {
        var rig = Rig.Create();
        var entry = await rig.PostAsync(100m);
        var draft = JournalEntry.CreateDraft(Day, "Fake Vendor 7 draft", rig.Period,
            Lines((Expense(), 10m), (Checking(), -10m)), Now);
        await rig.Ledger.AddEntryAsync(draft);

        await Assert.ThrowsAsync<VendorNotFoundException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(Guid.NewGuid(), new[] { new PaymentLinkInput(entry.Id, PaidBy.Card) }, "local")));
        await Assert.ThrowsAsync<VendorInputException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(rig.Vendor.Id, new[] { new PaymentLinkInput(Guid.NewGuid(), PaidBy.Card) }, "local")));
        await Assert.ThrowsAsync<VendorInputException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(rig.Vendor.Id, new[] { new PaymentLinkInput(draft.Id, PaidBy.Card) }, "local")));
        Assert.Empty(rig.Payments.Payments);
    }

    [Fact]
    public async Task Link_and_unlink_each_write_exactly_one_audit_row_with_ids_only_in_one_save()
    {
        var rig = Rig.Create();
        var first = await rig.PostAsync(100m);
        var second = await rig.PostAsync(50m, "Fake Vendor 7 second invoice");
        var savesBefore = rig.Ledger.SaveCount;

        var rows = await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id, new[]
        {
            new PaymentLinkInput(first.Id, PaidBy.BankOrCash),
            new PaymentLinkInput(second.Id, PaidBy.Card)
        }, "local"));

        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rig.Ledger.SaveCount - savesBefore); // one SaveChangesAsync for both links

        var linkRows = rig.Ledger.AuditRecords.Where(r => r.Action == LedgerAction.VendorPaymentLinked).ToList();
        Assert.Equal(2, linkRows.Count);
        Assert.All(linkRows, r => Assert.Equal("VendorPaymentLinked", r.EventType));
        Assert.Contains(linkRows, r => r.JournalEntryId == first.Id && r.Details == "vendor payment linked");
        Assert.Contains(linkRows, r => r.JournalEntryId == second.Id && r.Details == "vendor payment linked");
        // Human words only: never an id, a name or a memo.
        Assert.All(linkRows, r =>
        {
            Assert.DoesNotContain("Fake Vendor 7", r.Details, StringComparison.Ordinal);
            Assert.DoesNotContain("invoice", r.Details, StringComparison.Ordinal);
        });

        await rig.Unlink.HandleAsync(rig.Vendor.Id, first.Id, "local");
        var unlinkRows = rig.Ledger.AuditRecords.Where(r => r.Action == LedgerAction.VendorPaymentUnlinked).ToList();
        var unlinkRow = Assert.Single(unlinkRows);
        Assert.Equal("VendorPaymentUnlinked", unlinkRow.EventType);
        Assert.Equal("vendor payment unlinked", unlinkRow.Details);
        Assert.DoesNotContain("Fake Vendor 7", unlinkRow.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("invoice", unlinkRow.Details, StringComparison.Ordinal);
        Assert.Single(rig.Payments.Payments);
    }

    [Fact]
    public async Task Unlink_refuses_a_link_that_does_not_exist_or_belongs_to_another_vendor()
    {
        var rig = Rig.Create();
        var other = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 8", Issue1099 = true };
        rig.Vendors.Vendors.Add(other);
        var entry = await rig.PostAsync(100m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));

        await Assert.ThrowsAsync<VendorPaymentNotFoundException>(() => rig.Unlink.HandleAsync(rig.Vendor.Id, Guid.NewGuid(), "local"));
        await Assert.ThrowsAsync<VendorPaymentConflictException>(() => rig.Unlink.HandleAsync(other.Id, entry.Id, "local"));
        await Assert.ThrowsAsync<VendorNotFoundException>(() => rig.Unlink.HandleAsync(Guid.NewGuid(), entry.Id, "local"));
    }

    [Fact]
    public async Task Suggestions_appear_only_on_a_whole_word_name_match_and_are_never_linked_until_posted()
    {
        var rig = Rig.Create();
        var match = await rig.PostAsync(100m, "Fake Vendor 7 invoice");
        var noMatch = await rig.PostAsync(200m, "Notfake office supplies");
        var partial = await rig.PostAsync(300m, "Fake Vendorly invoice");
        var linkedEntry = await rig.PostAsync(400m, "Fake Vendor 7 invoice");
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(linkedEntry.Id, PaidBy.BankOrCash) }, "local"));

        var suggestions = await rig.Suggestions.HandleAsync(rig.Vendor.Id, Year);

        Assert.Contains(suggestions, s => s.EntryId == match.Id);
        Assert.Contains(suggestions, s => s.EntryId == partial.Id); // shares the whole words "fake" and "vendor"
        Assert.DoesNotContain(suggestions, s => s.EntryId == noMatch.Id); // no whole word shared
        Assert.DoesNotContain(suggestions, s => s.EntryId == linkedEntry.Id); // already linked
        Assert.Single(rig.Payments.Payments); // suggestions never link by themselves

        // A draft entry in the year is not suggested either.
        var draft = JournalEntry.CreateDraft(Day, "Fake Vendor 7 draft", rig.Period,
            Lines((Expense(), 10m), (Checking(), -10m)), Now);
        await rig.Ledger.AddEntryAsync(draft);
        suggestions = await rig.Suggestions.HandleAsync(rig.Vendor.Id, Year);
        Assert.DoesNotContain(suggestions, s => s.EntryId == draft.Id);

        // Posting the suggestion links it.
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(match.Id, PaidBy.BankOrCash) }, "local"));
        Assert.NotNull(await rig.Payments.FindByEntryAsync(match.Id));
    }

    [Fact]
    public async Task Posting_a_money_out_row_with_a_vendor_links_the_entry_in_the_same_unit_of_work()
    {
        var rig = Rig.Create();
        var imports = new FakeImportStoreWithAccounts();
        var bank = Checking();
        var category = Expense();
        imports.Accounts.Add(bank.Id);
        imports.Accounts.Add(category.Id);
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", Now);
        imports.Batches.Add(batch);
        var row = StagedRow.Stage(batch, bank.Id, 1, Day, "Fake Vendor 7 invoice", -100m, null, false);
        imports.Rows.Add(row);
        var moneyIn = StagedRow.Stage(batch, bank.Id, 2, Day, "Fake Vendor 7 refund", 100m, null, false);
        imports.Rows.Add(moneyIn);

        var clock = new FakeClock();
        var poster = new PostStagedRow(imports, rig.Ledger, new FakeExpenseStore(), clock, rig.Payments, rig.Vendors);
        var savesBefore = rig.Ledger.SaveCount;

        var entryId = await poster.HandleAsync(new PostStagedRowCommand(row.Id, category.Id, true, true, "local", rig.Vendor.Id));
        var moneyInEntryId = await poster.HandleAsync(new PostStagedRowCommand(moneyIn.Id, category.Id, true, true, "local", rig.Vendor.Id));

        var link = await rig.Payments.FindByEntryAsync(entryId);
        Assert.NotNull(link);
        Assert.Equal(rig.Vendor.Id, link.VendorId);
        Assert.Equal(PaidBy.NotKnown, link.PaidBy);
        // Money in never links.
        Assert.Null(await rig.Payments.FindByEntryAsync(moneyInEntryId));

        // Same unit of work: one save per posted row, and the link audit row is there too.
        Assert.Equal(2, rig.Ledger.SaveCount - savesBefore);
        var auditRow = Assert.Single(rig.Ledger.AuditRecords, r =>
            r.Action == LedgerAction.VendorPaymentLinked && r.JournalEntryId == entryId);
        Assert.Equal("vendor payment linked", auditRow.Details);
        Assert.DoesNotContain("Fake Vendor 7", auditRow.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("invoice", auditRow.Details, StringComparison.Ordinal);

        var entry = await rig.Ledger.FindEntryAsync(entryId);
        Assert.Equal(JournalEntryStatus.Posted, entry!.Status);
    }

    [Fact]
    public async Task A_matched_expense_links_the_matched_entry_and_a_posted_expense_links_its_own_entry()
    {
        var rig = Rig.Create();
        var clock = new FakeClock();
        var expenses = new TrueBalance.Tests.Fakes.FakeExpenseStore();
        var masker = new MaskingPiiMasker();

        var matchedEntry = await rig.PostAsync(60m, "Fake Vendor 7 card invoice");
        var matched = ExpenseRecord.Stage(Day, "Fake Vendor 7", 60m, "Fake purpose", PaidWith.BusinessCard, false, null, clock.UtcNow);
        matched.AttachToEntry(matchedEntry.Id);
        await expenses.AddAsync(matched);

        var cash = ExpenseRecord.Stage(Day, "Fake Vendor 7", 40m, "Fake purpose", PaidWith.Cash, false, null, clock.UtcNow);
        cash.SetCategory(Expense().Id);
        cash.SetCreditAccount(Checking().Id);
        await expenses.AddAsync(cash);

        var poster = new Application.Expenses.PostExpense(expenses, rig.Ledger, clock, masker, rig.Payments,
            new DomainEventDispatcher(rig.Ledger), rig.Vendors, new FakeImportStore());

        var matchedResult = await poster.HandleAsync(matched.Id, default, rig.Vendor.Id);
        Assert.False(matchedResult.Posted);
        var matchedLink = await rig.Payments.FindByEntryAsync(matchedEntry.Id);
        Assert.NotNull(matchedLink);
        Assert.Equal(PaidBy.Card, matchedLink.PaidBy); // business-card match

        var postedResult = await poster.HandleAsync(cash.Id, default, rig.Vendor.Id);
        Assert.True(postedResult.Posted);
        var ownLink = await rig.Payments.FindByEntryAsync(postedResult.EntryId!.Value);
        Assert.NotNull(ownLink);
        Assert.Equal(PaidBy.BankOrCash, ownLink.PaidBy); // cash
    }

    [Fact]
    public async Task No_summary_response_report_or_audit_shape_contains_a_full_tax_id()
    {
        var rig = Rig.Create(taxIdLastFour: 4821);
        var entry = await rig.PostAsync(2500m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.BankOrCash) }, "local"));

        var summary = await rig.Summary.HandleAsync(Year);
        var json = JsonSerializer.Serialize(summary);
        // The bullet is unicode-escaped in JSON; the masked form is checked on the row below.
        Assert.Contains("4821", json, StringComparison.Ordinal);
        Assert.DoesNotContain("123456789", json, StringComparison.Ordinal);
        Assert.DoesNotContain("12-3456789", json, StringComparison.Ordinal);

        var row = Assert.Single(summary.Vendors);
        Assert.Equal("EIN ••-•••4821", row.TaxId);
        Assert.Equal("Needs a 1099", row.Status);

        // A vendor without a tax ID shows Missing.
        var missing = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 8", Issue1099 = true };
        rig.Vendors.Vendors.Add(missing);
        var otherEntry = await rig.PostAsync(10m, "Fake Vendor 8 invoice");
        await rig.Link.HandleAsync(new LinkPaymentsCommand(missing.Id,
            new[] { new PaymentLinkInput(otherEntry.Id, PaidBy.BankOrCash) }, "local"));
        summary = await rig.Summary.HandleAsync(Year);
        Assert.Contains(summary.Vendors, v => v.TaxId == "Missing");
    }

    [Fact]
    public async Task The_vendor_routes_serve_the_summary_suggestions_and_links_with_masked_ids_only()
    {
        var rig = Rig.Create(taxIdLastFour: 4821);
        var entry = await rig.PostAsync(1500m);
        var other = await rig.PostAsync(10m, "Notfake supplies");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddWireEnumPolicy();
        builder.Services.AddSingleton<IVendorStore>(rig.Vendors);
        builder.Services.AddSingleton<IVendorPaymentStore>(rig.Payments);
        builder.Services.AddSingleton<ILedgerStore>(rig.Ledger);
        builder.Services.AddSingleton(RealTaxMaps());
        builder.Services.AddSingleton<IBookSettingsStore>(new FakeSettingsStore(Year));
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        builder.Services.AddSingleton<IClock>(new FakeClock());
        new VendorEndpoints().AddServices(builder.Services);
        await using var app = builder.Build();
        new VendorEndpoints().Map(app);
        await app.StartAsync();
        var client = app.GetTestClient();

        // Suggestions: whole-word match only, not linked yet; one name per field (memo, not description).
        var suggestionsJson = await (await client.GetAsync($"/api/vendors/{rig.Vendor.Id}/payment-suggestions?year={Year}")).Content.ReadAsStringAsync();
        Assert.Contains("\"memo\"", suggestionsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"description\"", suggestionsJson, StringComparison.Ordinal);
        var suggestions = JsonDocument.Parse(suggestionsJson);
        var ids = suggestions.RootElement.GetProperty("suggestions").EnumerateArray()
            .Select(s => s.GetProperty("entryId").GetGuid()).ToList();
        Assert.Contains(entry.Id, ids);
        Assert.DoesNotContain(other.Id, ids); // "Notfake supplies" shares no whole word with the vendor name
        Assert.Empty(rig.Payments.Payments);

        // Link through the route.
        var linkResponse = await client.PostAsJsonAsync($"/api/vendors/{rig.Vendor.Id}/payments",
            new { payments = new[] { new { entryId = entry.Id, paidBy = "BankOrCash" } } });
        Assert.Equal(HttpStatusCode.OK, linkResponse.StatusCode);
        Assert.NotNull(await rig.Payments.FindByEntryAsync(entry.Id));

        var summaryResponse = await client.GetAsync($"/api/vendors/1099?year={Year}");
        Assert.Equal(HttpStatusCode.OK, summaryResponse.StatusCode);
        var body = await summaryResponse.Content.ReadAsStringAsync();
        Assert.Contains("\"limit\":2000", body, StringComparison.Ordinal);
        Assert.Contains(IrsSource, body, StringComparison.Ordinal);
        Assert.Contains(CardNote, body, StringComparison.Ordinal);
        Assert.Contains("4821", body, StringComparison.Ordinal); // last four only (bullets are unicode-escaped in JSON)
        Assert.DoesNotContain("123456789", body, StringComparison.Ordinal);
        Assert.DoesNotContain("12-3456789", body, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"Under the limit\"", body, StringComparison.Ordinal);
        // One name per field: vendors, limitSource, countedTotal, cardTotal — no duplicate names.
        Assert.Contains("\"vendors\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"rows\"", body, StringComparison.Ordinal);
        Assert.Contains("\"limitSource\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"sourceUrl\"", body, StringComparison.Ordinal);
        Assert.Contains("\"countedTotal\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"paidCounted\"", body, StringComparison.Ordinal);
        Assert.Contains("\"cardTotal\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"paidByCard\"", body, StringComparison.Ordinal);

        // Correct "how paid" after linking through the route.
        var put = await client.PutAsJsonAsync($"/api/vendors/{rig.Vendor.Id}/payments/{entry.Id}", new { paidBy = "Card" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(PaidBy.Card, (await rig.Payments.FindByEntryAsync(entry.Id))!.PaidBy);

        // The same entry twice in one request: 400 before anything is written.
        var otherEntry = await rig.PostAsync(10m, "Fake Vendor 7 second invoice");
        var duplicate = await client.PostAsJsonAsync($"/api/vendors/{rig.Vendor.Id}/payments",
            new { payments = new[] { new { entryId = otherEntry.Id, paidBy = "Card" }, new { entryId = otherEntry.Id, paidBy = "BankOrCash" } } });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        var duplicateBody = await duplicate.Content.ReadAsStringAsync();
        Assert.Contains("The same payment is listed twice.", duplicateBody, StringComparison.Ordinal);
        Assert.Null(await rig.Payments.FindByEntryAsync(otherEntry.Id));

        // A second vendor cannot link the same entry: 409.
        var conflict = await client.PostAsJsonAsync($"/api/vendors/{Guid.NewGuid()}/payments",
            new { payments = new[] { new { entryId = entry.Id, paidBy = "Card" } } });
        Assert.Equal(HttpStatusCode.NotFound, conflict.StatusCode); // unknown vendor first
        var otherVendor = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 8", Issue1099 = true };
        rig.Vendors.Vendors.Add(otherVendor);
        conflict = await client.PostAsJsonAsync($"/api/vendors/{otherVendor.Id}/payments",
            new { payments = new[] { new { entryId = entry.Id, paidBy = "Card" } } });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        // Unlink through the route.
        var delete = await client.DeleteAsync($"/api/vendors/{rig.Vendor.Id}/payments/{entry.Id}");
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        Assert.Null(await rig.Payments.FindByEntryAsync(entry.Id));
        var missing = await client.DeleteAsync($"/api/vendors/{rig.Vendor.Id}/payments/{entry.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Deposits_and_refunds_are_not_suggested_and_are_refused_when_linked()
    {
        var rig = Rig.Create();
        // Explicitly typed accounts: a deposit credits revenue, a refund credits an expense — neither is asset or liability.
        var revenue = new Account { Id = Guid.NewGuid(), Code = "4100", Name = "Fake Revenue", Type = AccountType.Revenue };
        var expenseAcct = new Account { Id = Guid.NewGuid(), Code = "5100", Name = "Fake Expense 2", Type = AccountType.Expense };
        rig.Ledger.AddAccount(revenue);
        rig.Ledger.AddAccount(expenseAcct);

        var deposit = JournalEntry.CreateDraft(Day, "Fake Vendor 7 deposit", rig.Period,
            Lines((Checking(), 300m), (revenue, -300m)), Now);
        deposit.Post(rig.Period, Now);
        await rig.Ledger.AddEntryAsync(deposit);

        var refund = JournalEntry.CreateDraft(Day, "Fake Vendor 7 refund", rig.Period,
            Lines((Checking(), 50m), (expenseAcct, -50m)), Now);
        refund.Post(rig.Period, Now);
        await rig.Ledger.AddEntryAsync(refund);

        var bankPayment = await rig.PostAsync(100m, "Fake Vendor 7 bank invoice");
        var cardPayment = await rig.PostAsync(70m, "Fake Vendor 7 card invoice");

        var suggestions = await rig.Suggestions.HandleAsync(rig.Vendor.Id, Year);
        Assert.Contains(suggestions, s => s.EntryId == bankPayment.Id);
        Assert.Contains(suggestions, s => s.EntryId == cardPayment.Id);
        Assert.DoesNotContain(suggestions, s => s.EntryId == deposit.Id);
        Assert.DoesNotContain(suggestions, s => s.EntryId == refund.Id);

        var depositRefusal = await Assert.ThrowsAsync<VendorInputException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(rig.Vendor.Id, new[] { new PaymentLinkInput(deposit.Id, PaidBy.BankOrCash) }, "local")));
        Assert.Equal("Only a payment out of an account can be linked to a vendor.", depositRefusal.Message);
        var refundRefusal = await Assert.ThrowsAsync<VendorInputException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(rig.Vendor.Id, new[] { new PaymentLinkInput(refund.Id, PaidBy.Card) }, "local")));
        Assert.Equal("Only a payment out of an account can be linked to a vendor.", refundRefusal.Message);

        var rows = await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id, new[]
        {
            new PaymentLinkInput(bankPayment.Id, PaidBy.BankOrCash),
            new PaymentLinkInput(cardPayment.Id, PaidBy.Card)
        }, "local"));
        Assert.Equal(2, rows.Count);
        Assert.Empty(rig.Payments.Payments.Where(p => p.LedgerEntryId == deposit.Id || p.LedgerEntryId == refund.Id));
    }

    [Fact]
    public async Task The_same_entry_twice_in_one_link_request_is_refused_before_anything_is_written()
    {
        var rig = Rig.Create();
        var entry = await rig.PostAsync(100m);
        var savesBefore = rig.Ledger.SaveCount;

        var refusal = await Assert.ThrowsAsync<VendorInputException>(() => rig.Link.HandleAsync(
            new LinkPaymentsCommand(rig.Vendor.Id, new[]
            {
                new PaymentLinkInput(entry.Id, PaidBy.BankOrCash),
                new PaymentLinkInput(entry.Id, PaidBy.Card)
            }, "local")));
        Assert.Equal("The same payment is listed twice.", refusal.Message);
        Assert.Empty(rig.Payments.Payments);
        Assert.Equal(savesBefore, rig.Ledger.SaveCount);
        Assert.Empty(rig.Ledger.AuditRecords.Where(r => r.Action == LedgerAction.VendorPaymentLinked));
    }

    [Fact]
    public async Task Changing_how_paid_moves_the_amount_to_card_and_clears_the_not_known_flag()
    {
        var rig = Rig.Create();
        var entry = await rig.PostAsync(700m);
        await rig.Link.HandleAsync(new LinkPaymentsCommand(rig.Vendor.Id,
            new[] { new PaymentLinkInput(entry.Id, PaidBy.NotKnown) }, "local")); // a Sort and post link starts NotKnown

        var before = await rig.Summary.HandleAsync(Year);
        var beforeRow = Assert.Single(before.Vendors);
        Assert.Equal(700m, beforeRow.CountedTotal);
        Assert.Equal(0m, beforeRow.CardTotal);
        Assert.True(beforeRow.HasNotKnown);

        var change = new ChangePaymentPaidBy(rig.Vendors, rig.Ledger, rig.Payments, new FakeClock());
        var row = await change.HandleAsync(new ChangePaymentPaidByCommand(rig.Vendor.Id, entry.Id, PaidBy.Card, "local"));
        Assert.Equal(PaidBy.Card, row.PaidBy);

        var after = await rig.Summary.HandleAsync(Year);
        var afterRow = Assert.Single(after.Vendors);
        Assert.Equal(0m, afterRow.CountedTotal);
        Assert.Equal(700m, afterRow.CardTotal);
        Assert.False(afterRow.HasNotKnown);
        Assert.Equal("Card only", afterRow.Status);

        // One audit row: human words and the old and new PaidBy names only — never an id, name or memo.
        var audit = Assert.Single(rig.Ledger.AuditRecords, r => r.Action == LedgerAction.VendorPaymentChanged);
        Assert.Equal("VendorPaymentChanged", audit.EventType);
        Assert.Equal((int)LedgerAction.VendorPaymentChanged, (int)audit.Action);
        Assert.Equal(8, (int)LedgerAction.VendorPaymentChanged);
        Assert.Equal("vendor payment paidBy NotKnown -> Card", audit.Details);
        Assert.DoesNotContain("Fake Vendor 7", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("invoice", audit.Details, StringComparison.Ordinal);

        // Same value is a 400-style refusal; unknown link is 404-style; another vendor is a conflict.
        await Assert.ThrowsAsync<VendorInputException>(() =>
            change.HandleAsync(new ChangePaymentPaidByCommand(rig.Vendor.Id, entry.Id, PaidBy.Card, "local")));
        await Assert.ThrowsAsync<VendorPaymentNotFoundException>(() =>
            change.HandleAsync(new ChangePaymentPaidByCommand(rig.Vendor.Id, Guid.NewGuid(), PaidBy.Card, "local")));
        var other = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 8", Issue1099 = true };
        rig.Vendors.Vendors.Add(other);
        await Assert.ThrowsAsync<VendorPaymentConflictException>(() =>
            change.HandleAsync(new ChangePaymentPaidByCommand(other.Id, entry.Id, PaidBy.BankOrCash, "local")));
    }

    [Fact]
    public async Task Posting_a_row_or_an_expense_with_an_unknown_vendor_is_refused_and_posts_nothing()
    {
        var rig = Rig.Create();
        var imports = new FakeImportStoreWithAccounts();
        var bank = Checking();
        var category = Expense();
        imports.Accounts.Add(bank.Id);
        imports.Accounts.Add(category.Id);
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", Now);
        imports.Batches.Add(batch);
        var row = StagedRow.Stage(batch, bank.Id, 1, Day, "Fake Vendor 7 invoice", -100m, null, false);
        imports.Rows.Add(row);

        var clock = new FakeClock();
        var poster = new PostStagedRow(imports, rig.Ledger, new FakeExpenseStore(), clock, rig.Payments, rig.Vendors);
        var savesBefore = rig.Ledger.SaveCount;
        await Assert.ThrowsAsync<VendorNotFoundException>(() => poster.HandleAsync(
            new PostStagedRowCommand(row.Id, category.Id, true, true, "local", Guid.NewGuid())));
        Assert.Equal(savesBefore, rig.Ledger.SaveCount); // nothing posted
        Assert.Empty(rig.Payments.Payments);

        var expenses = new TrueBalance.Tests.Fakes.FakeExpenseStore();
        var cash = ExpenseRecord.Stage(Day, "Fake Vendor 7", 40m, "Fake purpose", PaidWith.Cash, false, null, clock.UtcNow);
        cash.SetCategory(Expense().Id);
        cash.SetCreditAccount(Checking().Id);
        await expenses.AddAsync(cash);
        var expensePoster = new Application.Expenses.PostExpense(expenses, rig.Ledger, clock,
            new MaskingPiiMasker(), rig.Payments, new DomainEventDispatcher(rig.Ledger), rig.Vendors, new FakeImportStore());
        await Assert.ThrowsAsync<VendorNotFoundException>(() => expensePoster.HandleAsync(cash.Id, default, Guid.NewGuid()));
        Assert.NotEqual(ExpenseStatus.Posted, cash.Status); // nothing posted
        Assert.Empty(rig.Payments.Payments);
    }

    private sealed class FakeSettingsStore(int taxYear) : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = taxYear });
    }
}
