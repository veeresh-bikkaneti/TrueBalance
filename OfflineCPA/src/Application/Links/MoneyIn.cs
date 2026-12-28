using Application.Charts;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Links;

public sealed record MoneyInCommand(DateOnly Date, string ReceivedFrom, decimal Amount, Guid IntoAccountId,
    Guid CategoryAccountId, EntryChoice Entry);

public sealed record MoneyInResult(Guid EntryId);

/// <summary>Household income: into a bank or cash account, filed under an income account.</summary>
public sealed class RecordMoneyIn(IBookSettingsStore settings, ILedgerStore ledger, IPiiMasker masker, BookLinking linking)
{
    public async Task<MoneyInResult> HandleAsync(MoneyInCommand command, CancellationToken ct = default)
    {
        if (!await settings.IsHouseholdAsync(ct))
            throw new LedgerRuleException("Money in is for household books.");
        if (command.Amount <= 0m)
            throw new LedgerRuleException("Amount must be greater than zero.");
        Money.Validated(command.Amount);
        if (string.IsNullOrWhiteSpace(command.ReceivedFrom))
            throw new LedgerRuleException("Say who the money came from.");
        await ledger.EnsureOpenForDateAsync(command.Date, ct);
        var accounts = await ledger.GetAccountsAsync(ct);
        if (!accounts.Any(a => a.Id == command.IntoAccountId && a.IsActive && a.Type == AccountType.Asset))
            throw new LedgerRuleException("Pick the bank or cash account the money went into.");
        if (!accounts.Any(a => a.Id == command.CategoryAccountId && a.IsActive && a.Type == AccountType.Revenue))
            throw new LedgerRuleException("Pick an income account.");
        var entryId = await linking.RecordAsync(new LinkRequest("money-in", Guid.NewGuid(), LinkRole.Origin, command.Date,
            command.IntoAccountId, command.Amount, command.CategoryAccountId, masker.Mask(command.ReceivedFrom.Trim()), command.Entry), ct);
        return new MoneyInResult(entryId);
    }
}
