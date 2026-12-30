using Application.Charts;
using Application.Expenses;
using Application.Interfaces;
using Application.Ledger;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Recurring;

/// <summary>This recurring period was already posted or skipped (409).</summary>
public sealed class RecurringConflictException(string message) : Exception(message);

public sealed record RecurringDueDto(
    Guid Id, string PeriodKey, DateOnly DueDate, int DaysLate, string Payee,
    decimal Amount, Guid CategoryAccountId, Guid MoneyAccountId, bool MoneyIn,
    IReadOnlyList<LinkCandidate> Candidates, string? UnpostedExpenseWarning);

public sealed record RecurringEntryDto(
    Guid Id, string Payee, bool MoneyIn, decimal Amount, Guid CategoryAccountId,
    Guid MoneyAccountId, RecurringFrequency Frequency, DateOnly AnchorDate, DateOnly NextDate, bool Stopped);

public sealed record SkippedOccurrenceDto(
    Guid OccurrenceId, Guid RecurringEntryId, string Payee, string PeriodKey, DateOnly DueDate);

public sealed record RecentOccurrenceDto(
    Guid OccurrenceId, Guid RecurringEntryId, string Payee, bool MoneyIn, string PeriodKey,
    DateOnly DueDate, string State, Guid? EntryId, DateOnly? PostedDate, decimal Amount,
    Guid CategoryAccountId, Guid MoneyAccountId, bool Reversed,
    string? Purpose = null, Guid? VendorId = null);

public sealed record RecurringOverviewDto(
    IReadOnlyList<RecurringDueDto> Due,
    IReadOnlyList<RecurringEntryDto> Entries,
    IReadOnlyList<SkippedOccurrenceDto> Skipped,
    IReadOnlyList<RecentOccurrenceDto> Recent);

public sealed record SaveRecurringEntryCommand(
    string Payee, bool MoneyIn, decimal Amount, Guid CategoryAccountId,
    Guid MoneyAccountId, RecurringFrequency Frequency, DateOnly FirstDate);

public sealed record PostRecurringCommand(
    Guid RecurringEntryId, string PeriodKey, DateOnly Date, decimal Amount,
    Guid MoneyAccountId, Guid CategoryAccountId, string? Purpose, Guid? VendorId, EntryChoice Entry);

public sealed record UpdateRecurringOccurrenceCommand(
    Guid OccurrenceId, DateOnly Date, decimal Amount, Guid MoneyAccountId,
    Guid CategoryAccountId, string? Purpose, Guid? VendorId, EntryChoice? Entry);

public sealed class RecurringUseCases(
    IRecurringStore store,
    ILedgerStore ledger,
    IExpenseStore expenses,
    IBookLinkStore links,
    BookLinking linking,
    IVendorStore vendors,
    IVendorPaymentStore vendorPayments,
    IBookSettingsStore settings,
    IPiiMasker masker,
    IClock clock)
{
    private const string LinkSource = "recurring";

    public async Task<RecurringOverviewDto> GetOverviewAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var allEntries = await store.ListEntriesAsync(ct);
        var occurrences = await store.ListOccurrencesAsync(ct);
        var allExpenses = await expenses.ListAsync(ct);
        var allLinks = await links.ListAsync(ct);

        var entryById = allEntries.ToDictionary(e => e.Id);
        var occByEntry = occurrences.GroupBy(o => o.RecurringEntryId)
            .ToDictionary(g => g.Key, g => (IReadOnlySet<string>)g.Select(o => o.PeriodKey).ToHashSet(StringComparer.Ordinal));
        var linkBySource = allLinks.Where(l => l.Source == LinkSource).ToDictionary(l => l.SourceId);

        var dueList = new List<RecurringDueDto>();
        var activeEntries = new List<RecurringEntryDto>();

        foreach (var entry in allEntries.Where(e => !e.Stopped))
        {
            var taken = occByEntry.GetValueOrDefault(entry.Id) ?? new HashSet<string>(StringComparer.Ordinal);
            activeEntries.Add(ToDto(entry, entry.NextDate(taken)));

            foreach (var (periodKey, dueDate) in entry.DueOccurrencesThrough(today, taken))
            {
                var signedAmount = entry.MoneyIn ? entry.Amount : -entry.Amount;
                var candidates = await linking.Candidates(entry.MoneyAccountId, signedAmount, dueDate, LinkRole.Origin, ct);
                var warning = !entry.MoneyIn && HasMatchingUnpostedExpense(entry, dueDate, allExpenses)
                    ? "An unposted expense for this payee and amount is already on file."
                    : null;
                dueList.Add(new RecurringDueDto(
                    entry.Id, periodKey, dueDate, Math.Max(0, today.DayNumber - dueDate.DayNumber),
                    entry.Payee, entry.Amount, entry.CategoryAccountId, entry.MoneyAccountId,
                    entry.MoneyIn, candidates, warning));
            }
        }

        var orderedDue = dueList
            .OrderBy(d => d.DueDate).ThenBy(d => d.Payee, StringComparer.Ordinal).ThenBy(d => d.Id)
            .ToList();
        var orderedEntries = activeEntries
            .OrderBy(e => e.NextDate).ThenBy(e => e.Payee, StringComparer.Ordinal).ThenBy(e => e.Id)
            .ToList();

        var skipped = occurrences
            .Where(o => o.State == RecurringOccurrence.StateSkipped && entryById.ContainsKey(o.RecurringEntryId))
            .OrderByDescending(o => o.DueDate).ThenByDescending(o => o.CreatedUtc)
            .Select(o => new SkippedOccurrenceDto(o.Id, o.RecurringEntryId, entryById[o.RecurringEntryId].Payee, o.PeriodKey, o.DueDate))
            .ToList();

        var allLines = await ledger.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue, ct);
        var linesByEntry = allLines.GroupBy(l => l.EntryId).ToDictionary(g => g.Key, g => g.ToList());
        var recent = new List<RecentOccurrenceDto>();
        foreach (var occ in occurrences
                     .Where(o => (o.State == RecurringOccurrence.StatePosted || o.State == RecurringOccurrence.StateLinked)
                                 && entryById.ContainsKey(o.RecurringEntryId))
                     .OrderByDescending(o => o.DueDate).ThenByDescending(o => o.CreatedUtc)
                     .Take(50))
        {
            var parent = entryById[occ.RecurringEntryId];
            var link = linkBySource.GetValueOrDefault(occ.Id);
            var entryLines = link is not null ? linesByEntry.GetValueOrDefault(link.EntryId) : null;
            var postedAmount = entryLines is { Count: > 0 }
                ? entryLines.Where(l => l.Amount > 0m).Sum(l => l.Amount)
                : parent.Amount;
            var reversed = entryLines is { Count: > 0 } && entryLines.All(l => l.Status == JournalEntryStatus.Reversed);
            DateOnly? postedDate = entryLines is { Count: > 0 } ? entryLines[0].Date : null;
            var moneyAccountId = entryLines is { Count: > 0 }
                ? (entryLines.FirstOrDefault(l => parent.MoneyIn ? l.Amount > 0m : l.Amount < 0m)?.AccountId ?? parent.MoneyAccountId)
                : parent.MoneyAccountId;
            var categoryAccountId = entryLines is { Count: > 0 }
                ? (entryLines.FirstOrDefault(l => parent.MoneyIn ? l.Amount < 0m : l.Amount > 0m)?.AccountId ?? parent.CategoryAccountId)
                : parent.CategoryAccountId;
            var memo = entryLines is { Count: > 0 } ? entryLines[0].Memo : null;
            var purposePrefix = $"{parent.Payee}: ";
            string? purpose = memo is not null && memo.StartsWith(purposePrefix, StringComparison.Ordinal)
                ? memo[purposePrefix.Length..]
                : null;
            var vendorPayment = link is not null ? await vendorPayments.FindByEntryAsync(link.EntryId, ct) : null;
            recent.Add(new RecentOccurrenceDto(
                occ.Id, occ.RecurringEntryId, parent.Payee, parent.MoneyIn, occ.PeriodKey, occ.DueDate,
                occ.State, link?.EntryId, postedDate, postedAmount,
                categoryAccountId, moneyAccountId, reversed, purpose, vendorPayment?.VendorId));
        }

        return new RecurringOverviewDto(orderedDue, orderedEntries, skipped, recent);
    }

    public async Task<RecurringEntryDto> CreateAsync(SaveRecurringEntryCommand command, CancellationToken ct = default)
    {
        var maskedPayee = ValidatePayee(command.Payee);
        ValidateAmount(command.Amount);
        ValidateDateRange(command.FirstDate);
        if (!Enum.IsDefined(command.Frequency))
            throw new LedgerRuleException("Pick weekly, monthly, or yearly.");
        await CategoryRules.ValidateAccountsAsync(ledger, command.MoneyAccountId, command.CategoryAccountId, command.MoneyIn, ct);

        var entry = new RecurringEntry
        {
            Id = Guid.NewGuid(),
            Payee = maskedPayee,
            MoneyIn = command.MoneyIn,
            Amount = command.Amount,
            CategoryAccountId = command.CategoryAccountId,
            MoneyAccountId = command.MoneyAccountId,
            Frequency = command.Frequency,
            AnchorDate = command.FirstDate,
            Stopped = false,
            CreatedUtc = clock.UtcNow
        };
        await store.AddEntryAsync(entry, ct);
        await store.SaveChangesAsync(ct);
        return ToDto(entry, entry.AnchorDate);
    }

    public async Task<RecurringEntryDto> UpdateAsync(Guid id, SaveRecurringEntryCommand command, CancellationToken ct = default)
    {
        var entry = await store.FindEntryAsync(id, ct) ?? throw new LedgerRuleException("That repeating entry was not found.");
        if (entry.Stopped)
            throw new LedgerRuleException("That repeating entry has already stopped.");
        var maskedPayee = ValidatePayee(command.Payee);
        ValidateAmount(command.Amount);
        ValidateDateRange(command.FirstDate);
        if (!Enum.IsDefined(command.Frequency))
            throw new LedgerRuleException("Pick weekly, monthly, or yearly.");
        await CategoryRules.ValidateAccountsAsync(ledger, command.MoneyAccountId, command.CategoryAccountId, command.MoneyIn, ct);

        entry.Payee = maskedPayee;
        entry.MoneyIn = command.MoneyIn;
        entry.Amount = command.Amount;
        entry.CategoryAccountId = command.CategoryAccountId;
        entry.MoneyAccountId = command.MoneyAccountId;
        entry.Frequency = command.Frequency;
        entry.AnchorDate = command.FirstDate;
        await store.SaveChangesAsync(ct);

        var taken = (await store.ListOccurrencesForEntryAsync(entry.Id, ct))
            .Select(o => o.PeriodKey).ToHashSet(StringComparer.Ordinal);
        return ToDto(entry, entry.NextDate(taken));
    }

    public async Task StopAsync(Guid id, CancellationToken ct = default)
    {
        var entry = await store.FindEntryAsync(id, ct) ?? throw new LedgerRuleException("That repeating entry was not found.");
        entry.Stopped = true;
        await store.SaveChangesAsync(ct);
    }

    public async Task<(Guid EntryId, Guid OccurrenceId)> PostAsync(PostRecurringCommand command, CancellationToken ct = default)
    {
        var entry = await store.FindEntryAsync(command.RecurringEntryId, ct)
            ?? throw new LedgerRuleException("That repeating entry was not found.");
        if (entry.Stopped)
            throw new LedgerRuleException("That repeating entry has stopped.");
        if (string.IsNullOrWhiteSpace(command.PeriodKey))
            throw new LedgerRuleException("Missing period key.");

        ValidateAmount(command.Amount);
        await EnsureOpenDateAsync(command.Date, ct);
        var (moneyAccount, _) = await CategoryRules.ValidateAccountsAsync(
            ledger, command.MoneyAccountId, command.CategoryAccountId, entry.MoneyIn, ct);

        var isHousehold = await settings.IsHouseholdAsync(ct);
        var memo = BuildMemo(entry.Payee, command.Purpose, isHousehold, entry.MoneyIn);
        if (!isHousehold && !entry.MoneyIn && command.VendorId is { } checkVendorId
            && await vendors.FindAsync(checkVendorId, ct) is null)
            throw new VendorNotFoundException();

        if (await store.FindOccurrenceByPeriodAsync(entry.Id, command.PeriodKey, ct) is not null)
            throw new RecurringConflictException("This period is already recorded.");

        var state = command.Entry?.Mode == "existing"
            ? RecurringOccurrence.StateLinked
            : RecurringOccurrence.StatePosted;
        var occurrence = new RecurringOccurrence
        {
            Id = Guid.NewGuid(),
            RecurringEntryId = entry.Id,
            PeriodKey = command.PeriodKey,
            DueDate = entry.DueDateForPeriodKey(command.PeriodKey, command.Date),
            State = state,
            CreatedUtc = clock.UtcNow
        };

        try
        {
            var entryId = await links.InTransactionAsync(async () =>
            {
                await store.AddOccurrenceAsync(occurrence, ct);
                var signedAmount = entry.MoneyIn ? command.Amount : -command.Amount;
                var postedId = await linking.RecordAsync(new LinkRequest(
                    LinkSource, occurrence.Id, LinkRole.Origin, command.Date,
                    command.MoneyAccountId, signedAmount, command.CategoryAccountId, memo, command.Entry!), ct);

                if (!isHousehold && !entry.MoneyIn && command.VendorId is { } vid)
                {
                    var paidBy = moneyAccount.Type == AccountType.Liability ? PaidBy.Card : PaidBy.BankOrCash;
                    await new LinkPayments(vendors, ledger, vendorPayments, clock).HandleAsync(
                        new LinkPaymentsCommand(vid, [new PaymentLinkInput(postedId, paidBy)], "local"), ct);
                }

                return postedId;
            }, ct);
            return (entryId, occurrence.Id);
        }
        catch (Exception ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new RecurringConflictException("This period is already recorded.");
        }
    }

    public async Task<SkippedOccurrenceDto> SkipAsync(Guid recurringEntryId, string periodKey, DateOnly? dueDate, CancellationToken ct = default)
    {
        var entry = await store.FindEntryAsync(recurringEntryId, ct)
            ?? throw new LedgerRuleException("That repeating entry was not found.");
        if (string.IsNullOrWhiteSpace(periodKey))
            throw new LedgerRuleException("Missing period key.");
        if (await store.FindOccurrenceByPeriodAsync(recurringEntryId, periodKey, ct) is not null)
            throw new RecurringConflictException("This period is already recorded.");

        var scheduledDue = dueDate ?? entry.DueDateForPeriodKey(periodKey, DateOnly.FromDateTime(clock.UtcNow));
        var occurrence = new RecurringOccurrence
        {
            Id = Guid.NewGuid(),
            RecurringEntryId = entry.Id,
            PeriodKey = periodKey,
            DueDate = scheduledDue,
            State = RecurringOccurrence.StateSkipped,
            CreatedUtc = clock.UtcNow
        };

        try
        {
            await store.AddOccurrenceAsync(occurrence, ct);
            await store.SaveChangesAsync(ct);
            return new SkippedOccurrenceDto(occurrence.Id, entry.Id, entry.Payee, occurrence.PeriodKey, occurrence.DueDate);
        }
        catch (Exception ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new RecurringConflictException("This period is already recorded.");
        }
    }

    public async Task<(Guid OccurrenceId, Guid EntryId, string State)> UpdateOccurrenceAsync(
        UpdateRecurringOccurrenceCommand command, CancellationToken ct = default)
    {
        var occurrence = await store.FindOccurrenceAsync(command.OccurrenceId, ct)
            ?? throw new LedgerRuleException("That repeating occurrence was not found.");
        if (occurrence.State == RecurringOccurrence.StateSkipped)
            throw new LedgerRuleException("Undo a skipped entry by deleting it.");

        var entry = await store.FindEntryAsync(occurrence.RecurringEntryId, ct)
            ?? throw new LedgerRuleException("That repeating entry was not found.");

        ValidateAmount(command.Amount);
        await EnsureOpenDateAsync(command.Date, ct);
        var (moneyAccount, _) = await CategoryRules.ValidateAccountsAsync(
            ledger, command.MoneyAccountId, command.CategoryAccountId, entry.MoneyIn, ct);

        var isHousehold = await settings.IsHouseholdAsync(ct);
        var memo = BuildMemo(entry.Payee, command.Purpose, isHousehold, entry.MoneyIn);
        if (!isHousehold && !entry.MoneyIn && command.VendorId is { } checkVendorId
            && await vendors.FindAsync(checkVendorId, ct) is null)
            throw new VendorNotFoundException();

        var newEntryId = await links.InTransactionAsync(async () =>
        {
            var existingLink = (await links.ListAsync(ct))
                .FirstOrDefault(l => l.Source == LinkSource && l.SourceId == occurrence.Id);
            if (existingLink is not null)
                await EnsureEntryPeriodOpenAsync(existingLink.EntryId, ct);

            var choice = command.Entry ?? (occurrence.State == RecurringOccurrence.StateLinked && existingLink is not null
                ? new EntryChoice("existing", existingLink.EntryId)
                : new EntryChoice("new"));

            var existingPayment = existingLink is not null
                ? await vendorPayments.FindByEntryAsync(existingLink.EntryId, ct)
                : null;
            var signedAmount = entry.MoneyIn ? command.Amount : -command.Amount;
            var willReplaceEntry = occurrence.State == RecurringOccurrence.StatePosted
                || (existingLink is not null && choice.Mode == "existing" && choice.EntryId != existingLink.EntryId)
                || choice.Mode == "new";

            if (existingPayment is not null && (willReplaceEntry || existingPayment.VendorId != command.VendorId))
            {
                await vendorPayments.RemoveAsync(existingPayment, ct);
                await VendorPaymentAudit.AppendAsync(
                    ledger, LedgerAction.VendorPaymentUnlinked, "local", clock.UtcNow, existingLink!.EntryId,
                    "vendor payment unlinked", ct);
                existingPayment = null;
            }

            var changedEntryId = await linking.ChangeAsync(new LinkRequest(
                LinkSource, occurrence.Id, LinkRole.Origin, command.Date,
                command.MoneyAccountId, signedAmount, command.CategoryAccountId, memo, choice), ct);

            if (!isHousehold && !entry.MoneyIn && command.VendorId is { } vid && existingPayment is null)
            {
                var paidBy = moneyAccount.Type == AccountType.Liability ? PaidBy.Card : PaidBy.BankOrCash;
                await new LinkPayments(vendors, ledger, vendorPayments, clock).HandleAsync(
                    new LinkPaymentsCommand(vid, [new PaymentLinkInput(changedEntryId, paidBy)], "local"), ct);
            }

            occurrence.State = choice.Mode == "existing"
                ? RecurringOccurrence.StateLinked
                : RecurringOccurrence.StatePosted;
            await store.SaveChangesAsync(ct);
            return changedEntryId;
        }, ct);

        return (occurrence.Id, newEntryId, occurrence.State);
    }

    public Task DeleteOccurrenceAsync(Guid occurrenceId, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var occurrence = await store.FindOccurrenceAsync(occurrenceId, ct)
            ?? throw new LedgerRuleException("That repeating occurrence was not found.");

        if (occurrence.State is RecurringOccurrence.StatePosted or RecurringOccurrence.StateLinked)
        {
            var existingLink = (await links.ListAsync(ct))
                .FirstOrDefault(l => l.Source == LinkSource && l.SourceId == occurrence.Id);
            if (existingLink is not null)
                await EnsureEntryPeriodOpenAsync(existingLink.EntryId, ct);
            await linking.RemoveAsync(LinkSource, occurrence.Id, ct);
        }

        store.RemoveOccurrence(occurrence);
        await store.SaveChangesAsync(ct);
        return true;
    }, ct);

    private bool HasMatchingUnpostedExpense(RecurringEntry entry, DateOnly dueDate, IReadOnlyList<ExpenseRecord> allExpenses)
        => allExpenses.Any(e => e.Status is not (ExpenseStatus.Posted or ExpenseStatus.Deleted)
            && e.Amount == entry.Amount
            && ExpenseMatcher.DateWithin(e.Date, dueDate)
            && ExpenseMatcher.PayeeSimilar(entry.Payee, e.PaidTo, masker));

    private string ValidatePayee(string? payee)
    {
        var trimmed = (payee ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new LedgerRuleException("Enter who this payment is to or from.");
        var masked = masker.Mask(trimmed);
        return masked.Length > RecurringEntry.MaxPayeeLength ? masked[..RecurringEntry.MaxPayeeLength] : masked;
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount <= 0m)
            throw new LedgerRuleException("Enter an amount, like 1500.00.");
        Money.Validated(amount);
    }

    private static void ValidateDateRange(DateOnly date)
    {
        if (date.Year is < 1900 or > 9999)
            throw new LedgerRuleException("Pick a valid date.");
    }

    private string BuildMemo(string maskedPayee, string? rawPurpose, bool isHousehold, bool moneyIn)
    {
        if (isHousehold || moneyIn) return maskedPayee;
        var purpose = (rawPurpose ?? string.Empty).Trim();
        if (purpose.Length == 0)
            throw new LedgerRuleException("A business expense needs a business purpose first.");
        return $"{maskedPayee}: {masker.Mask(purpose)}";
    }

    private async Task EnsureOpenDateAsync(DateOnly date, CancellationToken ct)
    {
        try
        {
            await ledger.EnsureOpenForDateAsync(date, ct);
        }
        catch (LedgerRuleException)
        {
            throw new LedgerRuleException($"{date.Year} is locked. Pick a date in an open year.");
        }
    }

    private async Task EnsureEntryPeriodOpenAsync(Guid entryId, CancellationToken ct)
    {
        await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
    }

    private static bool IsUniqueConstraintViolation(Exception ex)
    {
        if (!string.Equals(ex.GetType().Name, "DbUpdateException", StringComparison.Ordinal))
            return false;
        var msg = ex.InnerException?.Message ?? ex.Message;
        return msg.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("duplicate", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("23505", StringComparison.Ordinal);
    }

    private static RecurringEntryDto ToDto(RecurringEntry entry, DateOnly nextDate)
        => new(entry.Id, entry.Payee, entry.MoneyIn, entry.Amount, entry.CategoryAccountId,
            entry.MoneyAccountId, entry.Frequency, entry.AnchorDate, nextDate, entry.Stopped);
}
