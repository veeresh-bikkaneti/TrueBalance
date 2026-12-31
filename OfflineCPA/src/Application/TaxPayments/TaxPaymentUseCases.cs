using System.Text;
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
    IPaperStore papers, IImportStore imports, PostStagedRow posting)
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
        var request = await UseBankLineAsync(resolved.Request, ct);
        var confirmed = await EnsureNotDuplicateAsync(payment, request, input.DifferentFromLineIds, ct);
        await payments.AddAsync(payment, ct);
        if (request is null) await payments.SaveChangesAsync(ct);
        else await RecordWithNotesAsync(request, confirmed, ct);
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
            var request = await UseBankLineAsync(resolved.Request, ct);
            var confirmed = await EnsureNotDuplicateAsync(payment, request, input.DifferentFromLineIds, ct);
            if (request is not null) await RecordWithNotesAsync(request, confirmed, ct);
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
            // A picked account is saved even when nothing posts, so it gets the same checks.
            if (payment.Who == TaxPaymentChoices.Company && payment.CompanyAccountId is not null)
                TaxPaymentRules.CompanyAccount(accounts, payment.CompanyAccountId, payment.Federal);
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

    /// <summary>
    /// The duplicate check for a new posting. Refuses with <see cref="PossibleDuplicateException"/> for the first bank line or
    /// entry that holds this money and was not confirmed as a different payment. Returns the confirmed lines that really
    /// matched, and stores them on the payment, so a later edit is not blocked again.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> EnsureNotDuplicateAsync(TaxPayment payment, LinkRequest? request,
        IReadOnlyList<Guid>? confirmedNow, CancellationToken ct)
    {
        if (request?.Entry.Mode != "new") return Array.Empty<Guid>();
        var stored = ParseLineIds(payment.DifferentFromLineIds);
        var ignore = stored.Concat(confirmedNow ?? Array.Empty<Guid>()).ToHashSet();
        var first = await linking.FirstMatchAsync(request.MoneyAccountId, request.SignedAmount, request.Date, ignore, ct);
        if (first is { } line)
            throw new PossibleDuplicateException(
                "A bank line already matches this payment. Use that bank line, or say it is a different payment.",
                line, await linking.DescribeMatchAsync(line, request.SignedAmount, ct));
        var matches = await linking.PossibleMatchesAsync(request.MoneyAccountId, request.SignedAmount, request.Date, ct);
        var confirmed = (confirmedNow ?? Array.Empty<Guid>()).Distinct().Where(id => matches.Contains(id)).ToList();
        payment.DifferentFromLineIds = JoinLineIds(stored.Concat(confirmed));
        return confirmed;
    }

    /// <summary>
    /// "Use this bank line". A pending imported line is posted now, in this same save, against the payment's debit account,
    /// and the payment links to that new entry. A posted line links to its own entry. Anything else is refused.
    /// Record-only links (household books) never post, so they pass through unchanged.
    /// </summary>
    private async Task<LinkRequest?> UseBankLineAsync(LinkRequest? request, CancellationToken ct)
    {
        if (request is null || request.RecordOnly || request.Entry.Mode != "existing" || request.Entry.EntryId is not { } id)
            return request;
        if (await imports.FindRowAsync(id, ct) is not { } row) return request;
        if (row.Status == StagedRowStatus.Posted && row.JournalEntryId is { } posted)
            return request with { Entry = new EntryChoice("existing", posted) };
        var sameLine = row.Status == StagedRowStatus.Pending && row.BankAccountId == request.MoneyAccountId
            && row.Amount == request.SignedAmount && Math.Abs(row.Date.DayNumber - request.Date.DayNumber) <= ExpenseMatcher.DateWindowDays;
        if (!sameLine)
            throw new LedgerRuleException("That bank line can't be used here. It needs the same account and amount, within 3 days.");
        var entryId = await posting.HandleAsync(new PostStagedRowCommand(row.Id, request.OtherAccountId, false, false, "local"), ct);
        return request with { Entry = new EntryChoice("existing", entryId) };
    }

    /// <summary>Posts or links the request, then notes on the new entry each bank line confirmed as a different payment.</summary>
    private async Task RecordWithNotesAsync(LinkRequest request, IReadOnlyList<Guid> confirmed, CancellationToken ct)
    {
        var entryId = await linking.RecordAsync(request, ct);
        foreach (var line in confirmed) await linking.NoteDifferentPaymentAsync(entryId, line, ct);
    }

    private static List<Guid> ParseLineIds(string? text) =>
        (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => Guid.Parse(s)).ToList();

    private static string? JoinLineIds(IEnumerable<Guid> ids)
    {
        var text = string.Join(',', ids.Distinct());
        return text.Length == 0 ? null : text;
    }

    // Owner ruling: long numbers stay readable in this field only, such as the 15 digit EFTPS number (IRS IRM 3.17.277).
    // Card numbers are still masked, and so is everything around the long number (SSN, EIN and the rest).
    // Only an unbroken number of 10 or more digits is kept. Digits joined by spaces or hyphens go to the masker whole,
    // so a card or SSN can't slip through by being split.
    private string MaskConfirmation(string text)
    {
        var result = new StringBuilder();
        var from = 0;
        foreach (Match chain in Regex.Matches(text, "[0-9](?:[ -]*[0-9])*"))
        {
            if (chain.Length < 10 || !chain.Value.All(char.IsAsciiDigit)) continue;
            result.Append(MaskAround(text[from..chain.Index]))
                .Append(IsCardNumber(chain.Value) ? MaskedDigits(chain.Value) : chain.Value);
            from = chain.Index + chain.Length;
        }
        return result.Append(MaskAround(text[from..])).ToString();
    }

    private string MaskAround(string part) => part.Length == 0 ? part : masker.Mask(part);

    // 15 digits is also the EFTPS length, so only American Express (34 or 37) counts as a card there.
    private static bool IsCardNumber(string digits) =>
        digits.Length is >= 13 and <= 19 && PassesLuhn(digits)
        && (digits.Length != 15 || digits.StartsWith("34", StringComparison.Ordinal) || digits.StartsWith("37", StringComparison.Ordinal));

    /// <summary>The masker should mask a bare card number. If it hands the digits back unchanged, a fixed placeholder takes their place.</summary>
    private string MaskedDigits(string digits)
    {
        var masked = masker.Mask(digits);
        return masked == digits ? "[card number masked]" : masked;
    }

    private static bool PassesLuhn(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var digit = digits[digits.Length - 1 - i] - '0';
            if (i % 2 == 1) digit = digit * 2 > 9 ? digit * 2 - 9 : digit * 2;
            sum += digit;
        }
        return sum % 10 == 0;
    }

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
