using System.Text.RegularExpressions;
using Application.Expenses;
using Application.Interfaces;
using Application.Ledger;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.TaxPayments;

/// <summary>
/// Estimated tax payments (TD-038). Each save posts business money once, ties it to the ledger through
/// <see cref="BookLinking"/>, and keeps the tie in step with edits and deletes.
/// </summary>
public sealed class TaxPaymentUseCases(ITaxPaymentStore payments, IShareholderStore shareholders, IBookLinkStore links,
    ILedgerStore ledger, IBookSettingsStore settings, BookLinking linking, IClock clock, IPiiMasker masker,
    IPaperStore papers, IImportStore imports)
{
    public async Task<TaxPaymentOverview> GetAsync(int taxYear, CancellationToken ct = default)
    {
        var booksKind = await BooksKindAsync(ct);
        var rows = (await payments.ListAsync(taxYear, ct))
            .OrderBy(p => p.DatePaid).ThenBy(p => p.CreatedUtc).ThenBy(p => p.Id).ToList();
        var linkMap = await LinkMapAsync(ct);
        var reversed = await linking.ReversedSourceIdsAsync(linkMap.Values, ct);
        var counted = rows.Where(p => !reversed.Contains(p.Id)).ToList();
        var allShareholders = await shareholders.ListAsync(ct);
        var names = allShareholders.ToDictionary(s => s.Id, s => s.Name);
        var quarters = Enumerable.Range(1, 4)
            .Select(q => new QuarterTotal(q,
                counted.Where(p => p.Quarter == q && p.Federal).Sum(p => p.Amount),
                counted.Where(p => p.Quarter == q && p.StateName is not null).Sum(p => p.Amount)))
            .ToList();
        return new TaxPaymentOverview(taxYear, booksKind,
            counted.Where(p => p.Federal).Sum(p => p.Amount),
            counted.Where(p => p.StateName is not null).Sum(p => p.Amount),
            quarters,
            rows.Select(p => ToRow(p, linkMap, names, reversed)).ToList(),
            allShareholders.Select(s => new ShareholderRow(s.Id, s.Name)).ToList());
    }

    public Task<TaxPaymentRow> CreateAsync(TaxPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var booksKind = await BooksKindAsync(ct);
        var payment = new TaxPayment { Id = Guid.NewGuid(), CreatedUtc = clock.UtcNow };
        Apply(payment, input, booksKind);
        var resolved = await ResolveAsync(payment, input, booksKind, ct);
        await ledger.EnsureOpenForDateAsync(payment.DatePaid, ct);
        await RefuseDoubleCountAsync(resolved.Request, ct);
        await payments.AddAsync(payment, ct);
        if (resolved.Request is null) await payments.SaveChangesAsync(ct);
        else await linking.RecordAsync(resolved.Request, ct);
        return await RowAsync(payment, ct);
    }, ct);

    /// <summary>
    /// A change that moves money (amount, date, bank, debit account, or whether it posts) reverses the old entry once
    /// and posts the new one in the same transaction. Any other change only saves the row.
    /// </summary>
    public Task<TaxPaymentRow> UpdateAsync(Guid id, TaxPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var payment = await payments.FindAsync(id, ct) ?? throw NotFound();
        var booksKind = await BooksKindAsync(ct);
        var own = (await LinkMapAsync(ct)).Values.Where(l => l.SourceId == id);
        if ((await linking.ReversedSourceIdsAsync(own, ct)).Count > 0)
            throw new LedgerRuleException("This payment's entry was reversed, so it can't be changed. Delete the payment, then add it again.");
        var before = PostingKey(payment);
        Apply(payment, input, booksKind);
        var resolved = await ResolveAsync(payment, input, booksKind, ct);
        var oldLink = (await links.ListAsync(ct)).FirstOrDefault(l => l.Source == TaxPaymentRules.Source && l.SourceId == id);
        if (before != PostingKey(payment) || PostingStateChanged(oldLink, resolved.Request))
        {
            await ledger.EnsureOpenForDateAsync(payment.DatePaid, ct);
            await linking.RemoveAsync(TaxPaymentRules.Source, id, ct);
            await RefuseDoubleCountAsync(resolved.Request, ct);
            if (resolved.Request is not null) await linking.RecordAsync(resolved.Request, ct);
        }
        await payments.SaveChangesAsync(ct);
        return await RowAsync(payment, ct);
    }, ct);

    /// <summary>Reverses the posted entry once, or only removes the tie for a linked or record-only payment.</summary>
    public Task<bool> DeleteAsync(Guid id, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var payment = await payments.FindAsync(id, ct) ?? throw NotFound();
        await linking.RemoveAsync(TaxPaymentRules.Source, id, ct);
        payments.Remove(payment);
        await payments.SaveChangesAsync(ct);
        return true;
    }, ct);

    private static (decimal Amount, DateOnly DatePaid, Guid? PaidFrom, Guid Debit) PostingKey(TaxPayment payment) =>
        (payment.Amount, payment.DatePaid, payment.PaidFromAccountId, TaxPaymentRules.DebitKey(payment.Who, payment.CompanyAccountId));

    private static bool PostingStateChanged(BookLink? oldLink, LinkRequest? request)
    {
        if (oldLink is null || request is null) return (oldLink is null) != (request is null);
        return request.Entry.Mode == "existing"
            ? request.Entry.EntryId != oldLink.EntryId
            : !oldLink.PostedHere;
    }

    private async Task<Resolved> ResolveAsync(TaxPayment payment, TaxPaymentInput input, string booksKind, CancellationToken ct)
    {
        if (payment.Who == TaxPaymentChoices.Shareholder
            && await shareholders.FindAsync(payment.ShareholderId!.Value, ct) is null)
            throw new LedgerRuleException("Pick the shareholder this payment is for.");
        if (payment.PaperId is { } paperId && await papers.FindAsync(paperId, ct) is null)
            throw new LedgerRuleException("That attached paper was not found. Attach it again.");

        var accounts = await ledger.GetAccountsAsync(ct);
        var memo = masker.Mask($"{TaxPaymentRules.TypeLabel(payment.Type)}, {(payment.Federal ? "federal" : payment.StateName)}");

        if (booksKind == TaxPaymentRules.Household)
        {
            // Household books never post. The only choice is an entry already in the books, tied without a new posting.
            var bank = payment.PaidFromAccountId is { } paidFrom ? TaxPaymentRules.ActiveAccount(accounts, paidFrom).Id : (Guid?)null;
            if (input.Entry is null) return new Resolved(null, bank, null);
            if (input.Entry.Mode != "existing")
                throw new LedgerRuleException("Household books don't post tax payments. Use an entry already in your books, or save it without one.");
            if (bank is not { } bankId) throw new LedgerRuleException("Pick the account it was paid from, so the entry can be matched.");
            return new Resolved(null, bankId, new LinkRequest(TaxPaymentRules.Source, payment.Id, LinkRole.Origin,
                payment.DatePaid, bankId, -payment.Amount, Guid.Empty, memo, input.Entry, RecordOnly: true));
        }

        if (!TaxPaymentRules.Posts(booksKind, payment.Type, payment.PaidFromAccountId))
        {
            if (input.Entry is not null) throw new LedgerRuleException("Nothing posts for this payment, so there is no entry to pick.");
            return new Resolved(null, null, null);
        }

        var bankAccount = TaxPaymentRules.BankAccount(accounts, payment.PaidFromAccountId!.Value);
        var debit = payment.Who == TaxPaymentChoices.Company
            ? TaxPaymentRules.CompanyAccount(accounts, payment.CompanyAccountId, payment.Federal)
            : TaxPaymentRules.OwnerDrawsAccount(accounts);
        var entry = input.Entry ?? throw new LedgerRuleException("Say how to record this: post a new entry, or use one already in your books.");
        return new Resolved(debit.Id, bankAccount.Id, new LinkRequest(TaxPaymentRules.Source, payment.Id, LinkRole.Origin,
            payment.DatePaid, bankAccount.Id, -payment.Amount, debit.Id, memo, entry));
    }

    /// <summary>An imported bank line for this money is already there, so a new entry would count it twice.</summary>
    private async Task RefuseDoubleCountAsync(LinkRequest? request, CancellationToken ct)
    {
        if (request?.Entry?.Mode != "new") return;
        var from = request.Date.AddDays(-ExpenseMatcher.DateWindowDays);
        var to = request.Date.AddDays(ExpenseMatcher.DateWindowDays);
        var rows = (await imports.GetAccountRowsAsync(request.MoneyAccountId, from, to, ct))
            .Where(r => r.Amount == request.SignedAmount).ToList();
        var free = (await linking.Candidates(request.MoneyAccountId, request.SignedAmount, request.Date, ct: ct))
            .Select(c => c.EntryId).ToHashSet();
        if (rows.Any(r => r.Status == StagedRowStatus.Posted && r.JournalEntryId is { } entry && free.Contains(entry)))
            throw new LedgerRuleException("An imported bank line already matches this payment. Use an entry already in books instead.");
        if (rows.Any(r => r.Status == StagedRowStatus.Pending))
            throw new LedgerRuleException("A matching bank line is imported but not posted yet. Post it on Sort and post, then use an entry already in books.");
    }

    // Owner ruling: the 15 digit EFTPS number (IRS IRM 3.17.277) stays readable, everything around it is masked.
    // A 15 digit run starting 34 or 37 is an American Express card, so that one is masked too.
    private string MaskConfirmation(string text) =>
        string.Concat(Regex.Split(text, "(?<![0-9])((?!3[47])[0-9]{15})(?![0-9])")
            .Select((part, i) => i % 2 == 1 || part.Length == 0 ? part : masker.Mask(part)));

    private void Apply(TaxPayment payment, TaxPaymentInput input, string booksKind)
    {
        TaxPaymentRules.ValidateFields(input, booksKind);
        payment.TaxYear = input.TaxYear;
        payment.Who = input.Who;
        payment.ShareholderId = input.Who == TaxPaymentChoices.Shareholder ? input.ShareholderId : null;
        payment.Federal = input.Federal;
        payment.StateName = input.Federal ? null : masker.Mask(input.StateName!.Trim());
        payment.Type = input.Type;
        payment.Quarter = input.Type == TaxPaymentChoices.Extension ? null : input.Quarter;
        payment.DatePaid = input.DatePaid;
        payment.Amount = input.Amount;
        payment.Confirmation = string.IsNullOrWhiteSpace(input.Confirmation) ? null : MaskConfirmation(input.Confirmation.Trim());
        payment.PaidFromAccountId = input.PaidFromAccountId;
        payment.CompanyAccountId = input.Who == TaxPaymentChoices.Company ? input.CompanyAccountId : null;
        payment.PaperId = input.PaperId;
    }

    private async Task<string> BooksKindAsync(CancellationToken ct) =>
        (await settings.GetAsync(ct))?.Chart ?? throw new LedgerRuleException("Set up your books first.");

    private async Task<Dictionary<Guid, BookLink>> LinkMapAsync(CancellationToken ct) =>
        (await links.ListAsync(ct))
            .Where(l => l.Source == TaxPaymentRules.Source && l.Role == LinkRole.Origin)
            .ToDictionary(l => l.SourceId);

    private async Task<TaxPaymentRow> RowAsync(TaxPayment payment, CancellationToken ct)
    {
        var names = (await shareholders.ListAsync(ct)).ToDictionary(s => s.Id, s => s.Name);
        var linkMap = await LinkMapAsync(ct);
        return ToRow(payment, linkMap, names, await linking.ReversedSourceIdsAsync(linkMap.Values, ct));
    }

    private static TaxPaymentRow ToRow(TaxPayment p, IReadOnlyDictionary<Guid, BookLink> links, IReadOnlyDictionary<Guid, string> names,
        IReadOnlySet<Guid> reversed)
    {
        var link = links.GetValueOrDefault(p.Id);
        var mode = link is null ? "recordOnly" : link.PostedHere ? "posted" : "linked";
        return new TaxPaymentRow(p.Id, p.TaxYear, p.DatePaid, p.Quarter, p.Who, p.ShareholderId,
            p.ShareholderId is { } sid ? names.GetValueOrDefault(sid) : null, p.Federal, p.StateName, p.Type, p.Amount,
            p.Confirmation, p.PaidFromAccountId, p.CompanyAccountId, p.PaperId, link?.EntryId, mode, reversed.Contains(p.Id));
    }

    private static LedgerRuleException NotFound() => new("That tax payment was not found.");
}
