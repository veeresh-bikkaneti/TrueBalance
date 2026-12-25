using System.Text.RegularExpressions;

using Application.Interfaces;
using Application.Ledger;

using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Vendors;

/// <summary>Store for the link table between posted ledger entries and vendors. One entry pays at most one vendor.</summary>
public interface IVendorPaymentStore
{
    Task<VendorPayment?> FindByEntryAsync(Guid entryId, CancellationToken ct = default);

    Task<IReadOnlyList<VendorPayment>> ListByVendorAsync(Guid vendorId, CancellationToken ct = default);

    Task<IReadOnlyList<VendorPayment>> ListAllAsync(CancellationToken ct = default);

    Task AddAsync(VendorPayment payment, CancellationToken ct = default);

    Task RemoveAsync(VendorPayment payment, CancellationToken ct = default);

    Task SaveAsync(CancellationToken ct = default);
}

/// <summary>One payment the person wants to link to a vendor.</summary>
public sealed record PaymentLinkInput(Guid EntryId, PaidBy PaidBy);

public sealed record LinkPaymentsCommand(Guid VendorId, IReadOnlyList<PaymentLinkInput> Payments, string LocalUserId);

public sealed record VendorPaymentRow(Guid Id, Guid EntryId, PaidBy PaidBy);

/// <summary>That payment is already linked to a vendor (409).</summary>
public sealed class VendorPaymentConflictException(string message) : Exception(message);

/// <summary>That payment is not linked to any vendor (404).</summary>
public sealed class VendorPaymentNotFoundException() : Exception("That payment is not linked to a vendor.");

/// <summary>
/// Writes the one audit row a link or unlink produces. The row carries the entry id in its
/// structured column and human words in the details — never a raw id, a vendor name,
/// payee text or a memo (BG-161).
/// </summary>
public static class VendorPaymentAudit
{
    public static async Task AppendAsync(ILedgerStore ledger, LedgerAction action, string localUserId,
        DateTime occurredAtUtc, Guid entryId, string details, CancellationToken ct = default)
    {
        var record = LedgerAuditRecord.For(action, action.ToEventName(), localUserId, occurredAtUtc,
            entryId, null, details);
        await ledger.AppendAuditAsync(record, ct);
    }

    /// <summary>One row for a corrected "how paid": the entry id column and the old and new PaidBy names only.</summary>
    public static async Task AppendChangedAsync(ILedgerStore ledger, string localUserId,
        DateTime occurredAtUtc, Guid entryId, PaidBy oldPaidBy, PaidBy newPaidBy, CancellationToken ct = default)
    {
        var record = LedgerAuditRecord.For(LedgerAction.VendorPaymentChanged, LedgerAction.VendorPaymentChanged.ToEventName(),
            localUserId, occurredAtUtc, entryId, null, $"vendor payment paidBy {oldPaidBy} -> {newPaidBy}");
        await ledger.AppendAuditAsync(record, ct);
    }
}

/// <summary>
/// Only money out of an account can be a vendor payment: the entry must credit (a negative
/// posting to) an asset or liability account. A deposit or a refund never qualifies.
/// </summary>
/// <summary>A vendor link in a locked period changes a year that may already be filed, so it is refused.</summary>
public static class PaymentLockRule
{
    public const string RefusalMessage = "That payment is in a locked period. Reopen the period before changing its vendor link.";

    public static async Task EnsureOpenAsync(ILedgerStore ledger, Guid entryId, CancellationToken ct)
    {
        try
        {
            await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
        }
        catch (LedgerRuleException)
        {
            throw new VendorPaymentConflictException(RefusalMessage);
        }
    }
}

public static class PaymentOutRule
{
    public const string RefusalMessage = "Only a payment out of an account can be linked to a vendor.";

    public static async Task<bool> IsPaymentOutAsync(ILedgerStore ledger, JournalEntry entry, CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var typeById = accounts.ToDictionary(a => a.Id, a => a.Type);
        return entry.Postings.Any(p => p.Amount < 0m
            && typeById.TryGetValue(p.AccountId, out var type)
            && (type == AccountType.Asset || type == AccountType.Liability));
    }
}

/// <summary>
/// Links posted ledger entries to a vendor. Every link is validated (vendor exists, entry exists
/// and is Posted, entry not linked to any vendor yet), added, and written to the audit log with
/// human words only — all committed by one SaveChangesAsync.
/// </summary>
public sealed class LinkPayments(IVendorStore vendors, ILedgerStore ledger, IVendorPaymentStore payments, IClock clock)
{
    public async Task<IReadOnlyList<VendorPaymentRow>> HandleAsync(LinkPaymentsCommand command, CancellationToken ct = default)
    {
        // Refuse the whole request before writing anything when one entry is listed twice.
        if (command.Payments is not null
            && command.Payments.GroupBy(p => p.EntryId).Any(g => g.Count() > 1))
            throw new VendorInputException("The same payment is listed twice.");

        var vendor = await vendors.FindAsync(command.VendorId, ct) ?? throw new VendorNotFoundException();
        var now = clock.UtcNow;
        var rows = new List<VendorPaymentRow>();
        foreach (var input in command.Payments ?? [])
        {
            var entry = await ledger.FindEntryAsync(input.EntryId, ct)
                ?? throw new VendorInputException("That ledger entry does not exist.");
            if (entry.Status != JournalEntryStatus.Posted)
                throw new VendorInputException("Only a posted entry can be linked to a vendor.");
            if (!await PaymentOutRule.IsPaymentOutAsync(ledger, entry, ct))
                throw new VendorInputException(PaymentOutRule.RefusalMessage);
            if (await payments.FindByEntryAsync(input.EntryId, ct) is not null)
                throw new VendorPaymentConflictException("That payment is already linked to a vendor.");
            await PaymentLockRule.EnsureOpenAsync(ledger, entry.Id, ct);

            var payment = VendorPayment.Create(vendor.Id, entry.Id, input.PaidBy, now);
            await payments.AddAsync(payment, ct);
            await VendorPaymentAudit.AppendAsync(ledger, LedgerAction.VendorPaymentLinked, command.LocalUserId, now, entry.Id,
                "vendor payment linked", ct);
            rows.Add(new VendorPaymentRow(payment.Id, payment.LedgerEntryId, payment.PaidBy));
        }

        await ledger.SaveChangesAsync(ct);
        return rows;
    }
}

/// <summary>Removes one link. The link must exist and belong to the vendor; one audit row is written, human words only.</summary>
public sealed class UnlinkPayment(IVendorStore vendors, ILedgerStore ledger, IVendorPaymentStore payments, IClock clock)
{
    public async Task HandleAsync(Guid vendorId, Guid entryId, string localUserId, CancellationToken ct = default)
    {
        var vendor = await vendors.FindAsync(vendorId, ct) ?? throw new VendorNotFoundException();
        var payment = await payments.FindByEntryAsync(entryId, ct) ?? throw new VendorPaymentNotFoundException();
        if (payment.VendorId != vendor.Id)
            throw new VendorPaymentConflictException("That payment is linked to a different vendor.");
        await PaymentLockRule.EnsureOpenAsync(ledger, entryId, ct);

        await payments.RemoveAsync(payment, ct);
        await VendorPaymentAudit.AppendAsync(ledger, LedgerAction.VendorPaymentUnlinked, localUserId, clock.UtcNow, entryId,
            "vendor payment unlinked", ct);
        await ledger.SaveChangesAsync(ct);
    }
}

public sealed record ChangePaymentPaidByCommand(Guid VendorId, Guid EntryId, PaidBy PaidBy, string LocalUserId);

/// <summary>
/// Corrects how one linked payment was made. The link must exist and belong to the vendor;
/// one audit row (VendorPaymentChanged) holds the old and new PaidBy names only.
/// </summary>
public sealed class ChangePaymentPaidBy(IVendorStore vendors, ILedgerStore ledger, IVendorPaymentStore payments, IClock clock)
{
    public async Task<VendorPaymentRow> HandleAsync(ChangePaymentPaidByCommand command, CancellationToken ct = default)
    {
        var vendor = await vendors.FindAsync(command.VendorId, ct) ?? throw new VendorNotFoundException();
        var payment = await payments.FindByEntryAsync(command.EntryId, ct) ?? throw new VendorPaymentNotFoundException();
        if (payment.VendorId != vendor.Id)
            throw new VendorPaymentConflictException("That payment is linked to a different vendor.");
        if (payment.PaidBy == command.PaidBy)
            throw new VendorInputException("That payment already says that.");
        await PaymentLockRule.EnsureOpenAsync(ledger, command.EntryId, ct);

        var oldPaidBy = payment.PaidBy;
        payment.ChangePaidBy(command.PaidBy);
        await VendorPaymentAudit.AppendChangedAsync(ledger, command.LocalUserId, clock.UtcNow,
            payment.LedgerEntryId, oldPaidBy, command.PaidBy, ct);
        await ledger.SaveChangesAsync(ct);
        return new VendorPaymentRow(payment.Id, payment.LedgerEntryId, payment.PaidBy);
    }
}

/// <summary>One linked payment inside the 1099 summary: the entry's date, its debit total, how it was paid, and whether it was reversed.</summary>
public sealed record Vendor1099Payment(Guid EntryId, DateOnly Date, decimal Amount, PaidBy PaidBy, bool Reversed);

/// <summary>One vendor's 1099 row for a tax year. Tax ID is kind and last four only, or "Missing". Status is a pill text, "Not marked for 1099", or null when the year has no limit data.</summary>
public sealed record Vendor1099Row(
    Guid VendorId, string Name, bool Issue1099, string? TaxIdKind, string? TaxIdLastFour, string TaxId,
    decimal PaidTotal, decimal CountedTotal, decimal CardTotal,
    bool HasNotKnown, bool HasReversed, string? Status, IReadOnlyList<Vendor1099Payment> Payments);

/// <summary>The 1099 vendor summary for one tax year, with the year's limit and its source. Recordkeeping support only; not tax advice.</summary>
public sealed record Vendor1099Summary(
    int Year, decimal? Limit, string? LimitSource, string? NoLimitMessage,
    string CardNote, string NotKnownNote, IReadOnlyList<Vendor1099Row> Vendors, DateOnly? GeneratedOn = null);

/// <summary>
/// Adds up what the business paid each vendor in a tax year from its posted books. The tax year of a
/// payment is its entry's date; the amount paid is the sum of the entry's debit postings. A reversed
/// entry, and the reversing entry itself, count zero and are flagged Reversed. Card payments are shown
/// but not counted toward the limit. Not-known payments count and flag the row.
/// </summary>
public sealed class Get1099Summary(
    IVendorStore vendors,
    ILedgerStore ledger,
    IVendorPaymentStore payments,
    ITaxMapCatalog taxMaps,
    IClock? clock = null,
    IPiiMasker? masker = null,
    IBookSettingsStore? settings = null)
{
    /// <summary>Verified against the IRS instructions for Forms 1099-MISC and 1099-NEC (see the year's tax-map source).</summary>
    public const string CardNote = "Card payments are shown but not counted: the card company reports those.";

    public const string NotKnownNote = "Some payments don't say how they were paid";

    public const string NoLimitMessage = "No 1099 limit in the tax-year data for this year";

    public async Task<Vendor1099Summary> HandleAsync(int year, CancellationToken ct = default)
    {
        var links = await payments.ListAllAsync(ct);
        var vendorById = (await vendors.ListAsync(ct)).ToDictionary(v => v.Id);
        var business = settings is null ? null : (await settings.GetAsync(ct))?.BusinessName;
        var notCounted = (await ledger.GetAccountsAsync(ct)).Where(a => a.Type != AccountType.Expense).Select(a => a.Id).ToHashSet();
        var limitKnown = taxMaps.TryGetForm1099Threshold(year, out var limit, out var limitSource);

        var rows = new List<Vendor1099Row>();
        foreach (var group in links.Where(l => vendorById.ContainsKey(l.VendorId))
                     .GroupBy(l => l.VendorId)
                     .OrderBy(g => vendorById[g.Key].Name, StringComparer.Ordinal))
        {
            var vendor = vendorById[group.Key];
            var paymentsInYear = new List<(VendorPayment Link, JournalEntry Entry)>();
            foreach (var link in group)
            {
                var entry = await ledger.FindEntryAsync(link.LedgerEntryId, ct);
                if (entry is not null && entry.Date.Year == year)
                    paymentsInYear.Add((link, entry));
            }

            if (paymentsInYear.Count == 0)
                continue;

            var details = new List<Vendor1099Payment>();
            var laterReversal = new HashSet<Guid>();
            foreach (var (_, original) in paymentsInYear)
            {
                // A payment counts in its own year. A reversal dated in a later year must not change a year already filed.
                if (original.Status == JournalEntryStatus.Reversed && original.ReversedByEntryId is { } byId
                    && await ledger.FindEntryAsync(byId, ct) is { } reversal && reversal.Date.Year > year)
                    laterReversal.Add(original.Id);
            }

            decimal paidTotal = 0m, countedTotal = 0m, cardTotal = 0m;
            var hasNotKnown = false;
            var hasReversed = false;
            foreach (var (link, entry) in paymentsInYear.OrderBy(p => p.Entry.Date).ThenBy(p => p.Link.Id))
            {
                var reversed = (entry.Status == JournalEntryStatus.Reversed && !laterReversal.Contains(entry.Id))
                    || entry.ReversesEntryId is not null;
                // Only money on an expense or cost of goods account counts (a loan or card payoff does not).
                var amount = entry.Postings.Where(p => p.Amount > 0m && !notCounted.Contains(p.AccountId)).Sum(p => p.Amount);
                details.Add(new Vendor1099Payment(entry.Id, entry.Date, amount, link.PaidBy, reversed));
                if (reversed)
                {
                    hasReversed = true;
                    continue;
                }

                paidTotal += amount;
                if (link.PaidBy == PaidBy.Card)
                    cardTotal += amount;
                else
                {
                    countedTotal += amount;
                    if (link.PaidBy == PaidBy.NotKnown)
                        hasNotKnown = true;
                }
            }

            var shownName = masker is null ? vendor.Name : VendorNamePrivacy.Show(masker, vendor.Name, business);
            rows.Add(new Vendor1099Row(
                vendor.Id, shownName, vendor.Issue1099, vendor.TaxIdKind, vendor.TaxIdLastFour, TaxIdText(vendor),
                paidTotal, countedTotal, cardTotal,
                hasNotKnown, hasReversed, Status(vendor, limitKnown, limit, countedTotal, cardTotal), details));
        }

        return new Vendor1099Summary(
            year,
            limitKnown ? limit : null,
            limitKnown ? limitSource : null,
            limitKnown ? null : NoLimitMessage,
            CardNote,
            NotKnownNote,
            rows,
            clock is null ? null : DateOnly.FromDateTime(clock.UtcNow));
    }

    /// <summary>"EIN ••-•••4821" style, or "Missing". Never the full tax ID.</summary>
    internal static string TaxIdText(Vendor vendor) =>
        string.IsNullOrWhiteSpace(vendor.TaxIdKind) || string.IsNullOrWhiteSpace(vendor.TaxIdLastFour)
            ? "Missing"
            : $"{vendor.TaxIdKind.ToUpperInvariant()} ••-•••{vendor.TaxIdLastFour}";

    private static bool IsCorporation(Vendor vendor) => vendor.BusinessType
        is VendorBusinessType.CCorporation or VendorBusinessType.SCorporation or VendorBusinessType.LlcCorporation;

    private static string? Status(Vendor vendor, bool limitKnown, decimal limit, decimal countedTotal, decimal cardTotal)
    {
        if (!vendor.Issue1099)
            return "Not marked for 1099";
        if (IsCorporation(vendor) && !vendor.IsAttorney)
            return "Exempt: corporation";
        if (vendor.PaymentKind == VendorPaymentKind.GoodsOnly && !vendor.IsAttorney)
            return "Goods only";
        if (!limitKnown)
            return null;
        if (countedTotal >= limit)
            return "Needs a 1099";
        if (countedTotal == 0m && cardTotal > 0m)
            return "Card only";
        return "Under the limit";
    }
}

/// <summary>One suggested payment: a posted, unreversed, unlinked entry whose memo shares a whole word with the vendor's name.</summary>
public sealed record PaymentSuggestion(Guid EntryId, DateOnly Date, string Memo, decimal Amount);

/// <summary>
/// Lists payment suggestions for a vendor: posted, unreversed, unlinked entries in the year whose
/// memo shares a whole word (lowercased, split on non-alphanumerics) with the vendor's stored name.
/// Masked text compares to masked text. A suggestion is never linked until the person links it.
/// </summary>
public sealed class GetPaymentSuggestions(IVendorStore vendors, ILedgerStore ledger, IVendorPaymentStore payments)
{
    public async Task<IReadOnlyList<PaymentSuggestion>> HandleAsync(Guid vendorId, int year, CancellationToken ct = default)
    {
        var vendor = await vendors.FindAsync(vendorId, ct) ?? throw new VendorNotFoundException();
        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        var lines = await ledger.GetLedgerLinesAsync(from, to, ct);
        var linkedEntryIds = (await payments.ListAllAsync(ct)).Select(p => p.LedgerEntryId).ToHashSet();
        var vendorWords = Words(vendor.Name);

        var result = new List<PaymentSuggestion>();
        foreach (var group in lines.Where(l => !linkedEntryIds.Contains(l.EntryId)).GroupBy(l => l.EntryId))
        {
            var entry = await ledger.FindEntryAsync(group.Key, ct);
            if (entry is null || entry.Status != JournalEntryStatus.Posted || entry.ReversesEntryId is not null)
                continue;
            if (!await PaymentOutRule.IsPaymentOutAsync(ledger, entry, ct))
                continue; // a deposit or a refund is never a payment to this vendor
            if (!Words(entry.Memo).Overlaps(vendorWords))
                continue;
            var amount = entry.Postings.Where(p => p.Amount > 0m).Sum(p => p.Amount);
            result.Add(new PaymentSuggestion(entry.Id, entry.Date, entry.Memo, amount));
        }

        return result.OrderByDescending(s => s.Amount).ThenBy(s => s.Date).ThenBy(s => s.EntryId).ToList();
    }

    internal static HashSet<string> Words(string text)
    {
        var matches = Regex.Split(text.ToLowerInvariant(), @"[^\p{L}\p{N}]+");
        return matches.Where(w => w.Length > 0).ToHashSet(StringComparer.Ordinal);
    }
}

public sealed record ContractLaborRow(string PaidTo, decimal Amount, string Status);

public sealed record ContractLaborCheck(int Year, decimal Total, IReadOnlyList<ContractLaborRow> Rows);

/// <summary>TD-085: who the Schedule C line 11 (contract labor) money went to, checked against the 1099 summary.</summary>
public sealed class GetContractLaborCheck(ILedgerStore ledger, IVendorPaymentStore payments, Get1099Summary summary)
{
    private const string ContractLaborLine = "SCHC-11";

    public const string NoVendor = "No vendor linked";

    public async Task<ContractLaborCheck> HandleAsync(int year, CancellationToken ct = default)
    {
        var accounts = (await ledger.GetAccountsAsync(ct))
            .Where(a => a.TaxLineId == ContractLaborLine).Select(a => a.Id).ToHashSet();
        var lines = await ledger.GetLedgerLinesAsync(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), ct);
        var vendorByEntry = (await payments.ListAllAsync(ct)).ToDictionary(p => p.LedgerEntryId, p => p.VendorId);
        var vendors = (await summary.HandleAsync(year, ct)).Vendors.ToDictionary(v => v.VendorId);

        // A reversal is charged to the vendor of the entry it reverses, so the two net to zero.
        var byVendor = new Dictionary<Guid, decimal>();
        foreach (var group in lines.Where(l => accounts.Contains(l.AccountId)).GroupBy(l => l.EntryId))
        {
            var entry = await ledger.FindEntryAsync(group.Key, ct);
            var vendorId = vendorByEntry.GetValueOrDefault(entry?.ReversesEntryId ?? group.Key);
            byVendor[vendorId] = byVendor.GetValueOrDefault(vendorId) + group.Sum(l => l.Amount);
        }

        var rows = byVendor.Where(p => p.Value != 0m).Select(p => vendors.TryGetValue(p.Key, out var vendor)
                ? new ContractLaborRow(vendor.Name, p.Value, vendor.Status ?? "Listed")
                : new ContractLaborRow("-", p.Value, NoVendor))
            .OrderByDescending(r => r.Amount).ToList();
        return new ContractLaborCheck(year, rows.Sum(r => r.Amount), rows);
    }
}
