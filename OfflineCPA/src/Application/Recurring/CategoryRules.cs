using Application.Expenses;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Recurring;

public sealed record CategoryRuleDto(
    Guid Id, int SortOrder, string PayeeContains, bool MoneyIn,
    Guid CategoryAccountId, Guid MoneyAccountId, bool Learned, DateTime CreatedUtc);

public sealed record SaveCategoryRuleCommand(
    string PayeeContains, bool MoneyIn, Guid CategoryAccountId, Guid MoneyAccountId);

public sealed record CategoryRuleSuggestion(Guid CategoryAccountId, Guid MoneyAccountId, Guid RuleId);

/// <summary>Shared validation and ordered rule matching for category suggestions. Never posts entries.</summary>
public static class CategoryRules
{
    public static CategoryRule? Match(
        IReadOnlyList<CategoryRule> rules, string? payee, bool moneyIn, IPiiMasker? masker = null, bool userOnly = false)
    {
        if (string.IsNullOrWhiteSpace(payee)) return null;
        var rawKey = ExpenseMatcher.MatchKeyOf(payee);
        if (rawKey.Length == 0) return null;

        string? maskedKey = null;
        if (masker is not null && !payee.Contains(" fp:", StringComparison.Ordinal))
            maskedKey = ExpenseMatcher.MatchKeyOf(masker.Mask(payee));

        foreach (var rule in rules
                     .Where(r => r.MoneyIn == moneyIn && (!userOnly || !r.Learned))
                     .OrderBy(r => r.Learned)
                     .ThenBy(r => r.SortOrder)
                     .ThenBy(r => r.CreatedUtc)
                     .ThenBy(r => r.Id))
        {
            var pattern = ExpenseMatcher.MatchKeyOf(rule.PayeeContains);
            if (pattern.Length == 0) continue;
            if (rawKey.Contains(pattern, StringComparison.Ordinal)
                || (maskedKey is not null && maskedKey.Contains(pattern, StringComparison.Ordinal)))
                return rule;
            if (masker is not null)
            {
                var likeKey = ExpenseMatcher.MatchKeyOf(masker.MaskLike(payee, rule.PayeeContains));
                if (likeKey.Contains(pattern, StringComparison.Ordinal))
                    return rule;
            }
        }

        return null;
    }

    /// <summary>Upserts a learned rule for a posted staged row unless a user rule already matches it.</summary>
    public static async Task UpsertLearnedAsync(
        IRecurringStore store, string maskedPayee, bool moneyIn, Guid categoryAccountId,
        Guid moneyAccountId, DateTime now, CancellationToken ct = default)
    {
        var trimmed = (maskedPayee ?? string.Empty).Trim();
        var key = ExpenseMatcher.MatchKeyOf(trimmed);
        if (key.Length == 0) return;

        var rules = await store.ListRulesAsync(ct);
        if (Match(rules, trimmed, moneyIn, userOnly: true) is not null)
            return;

        var existing = rules.FirstOrDefault(r => r.Learned && r.MoneyIn == moneyIn && ExpenseMatcher.MatchKeyOf(r.PayeeContains) == key);
        if (existing is not null)
        {
            existing.CategoryAccountId = categoryAccountId;
            existing.MoneyAccountId = moneyAccountId;
            existing.CreatedUtc = now;
            return;
        }

        var nextOrder = rules.Count == 0 ? 1 : rules.Max(r => r.SortOrder) + 1;
        await store.AddRuleAsync(new CategoryRule
        {
            Id = Guid.NewGuid(),
            SortOrder = nextOrder,
            PayeeContains = trimmed.Length > CategoryRule.MaxPayeeLength ? trimmed[..CategoryRule.MaxPayeeLength] : trimmed,
            MoneyIn = moneyIn,
            CategoryAccountId = categoryAccountId,
            MoneyAccountId = moneyAccountId,
            Learned = true,
            CreatedUtc = now
        }, ct);
    }

    internal static async Task<(Account Money, Account Category)> ValidateAccountsAsync(
        ILedgerStore ledger, Guid moneyAccountId, Guid categoryAccountId, bool moneyIn, CancellationToken ct)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var money = accounts.FirstOrDefault(a => a.Id == moneyAccountId && a.IsActive)
            ?? throw new LedgerRuleException("Pick an active bank or card account.");
        if (money.Type is not (AccountType.Asset or AccountType.Liability))
            throw new LedgerRuleException("Pick an active bank or card account.");

        var category = accounts.FirstOrDefault(a => a.Id == categoryAccountId && a.IsActive)
            ?? throw new LedgerRuleException(moneyIn ? "Pick an active income category account." : "Pick an active expense category account.");
        if (category.Id == money.Id)
            throw new LedgerRuleException("Category and money account must be different.");
        var expectedCategoryType = moneyIn ? AccountType.Revenue : AccountType.Expense;
        if (category.Type != expectedCategoryType)
            throw new LedgerRuleException(moneyIn
                ? "Money in must use an income category account."
                : "Money out must use an expense category account.");

        return (money, category);
    }

    internal static void NormalizeSortOrder(IEnumerable<CategoryRule> rules)
    {
        var order = 1;
        foreach (var rule in rules.OrderBy(r => r.Learned).ThenBy(r => r.SortOrder).ThenBy(r => r.CreatedUtc).ThenBy(r => r.Id))
            rule.SortOrder = order++;
    }
}

public sealed class CategoryRuleUseCases(IRecurringStore store, ILedgerStore ledger, IPiiMasker masker, IClock clock)
{
    public async Task<IReadOnlyList<CategoryRuleDto>> ListAsync(CancellationToken ct = default)
        => (await store.ListRulesAsync(ct)).Select(ToDto).ToList();

    public async Task<CategoryRuleDto> CreateAsync(SaveCategoryRuleCommand command, CancellationToken ct = default)
    {
        var masked = MaskPayeeContains(command.PayeeContains);
        await CategoryRules.ValidateAccountsAsync(ledger, command.MoneyAccountId, command.CategoryAccountId, command.MoneyIn, ct);

        var existing = (await store.ListRulesAsync(ct)).ToList();
        var maxUserOrder = existing.Where(r => !r.Learned).Select(r => r.SortOrder).DefaultIfEmpty(0).Max();
        var rule = new CategoryRule
        {
            Id = Guid.NewGuid(),
            SortOrder = maxUserOrder + 1,
            PayeeContains = masked,
            MoneyIn = command.MoneyIn,
            CategoryAccountId = command.CategoryAccountId,
            MoneyAccountId = command.MoneyAccountId,
            Learned = false,
            CreatedUtc = clock.UtcNow
        };
        await store.AddRuleAsync(rule, ct);
        existing.Add(rule);
        CategoryRules.NormalizeSortOrder(existing);
        await store.SaveChangesAsync(ct);
        return ToDto(rule);
    }

    public async Task<CategoryRuleDto> UpdateAsync(Guid id, SaveCategoryRuleCommand command, CancellationToken ct = default)
    {
        var rule = await store.FindRuleAsync(id, ct) ?? throw new LedgerRuleException("That category rule was not found.");
        var masked = MaskPayeeContains(command.PayeeContains);
        await CategoryRules.ValidateAccountsAsync(ledger, command.MoneyAccountId, command.CategoryAccountId, command.MoneyIn, ct);

        rule.PayeeContains = masked;
        rule.MoneyIn = command.MoneyIn;
        rule.CategoryAccountId = command.CategoryAccountId;
        rule.MoneyAccountId = command.MoneyAccountId;
        await store.SaveChangesAsync(ct);
        return ToDto(rule);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var rule = await store.FindRuleAsync(id, ct) ?? throw new LedgerRuleException("That category rule was not found.");
        store.RemoveRule(rule);
        var remaining = (await store.ListRulesAsync(ct)).Where(r => r.Id != id).ToList();
        CategoryRules.NormalizeSortOrder(remaining);
        await store.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<CategoryRuleDto>> MoveAsync(Guid id, bool up, CancellationToken ct = default)
    {
        var all = (await store.ListRulesAsync(ct)).ToList();
        var target = all.FirstOrDefault(r => r.Id == id) ?? throw new LedgerRuleException("That category rule was not found.");
        var group = all.Where(r => r.Learned == target.Learned).ToList();
        var idx = group.FindIndex(r => r.Id == id);
        var swapIdx = up ? idx - 1 : idx + 1;
        if (idx >= 0 && swapIdx >= 0 && swapIdx < group.Count)
        {
            (group[idx].SortOrder, group[swapIdx].SortOrder) = (group[swapIdx].SortOrder, group[idx].SortOrder);
            CategoryRules.NormalizeSortOrder(all);
            await store.SaveChangesAsync(ct);
        }
        return (await store.ListRulesAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<CategoryRuleSuggestion?> SuggestAsync(string? payee, bool moneyIn, CancellationToken ct = default)
    {
        var rules = await store.ListRulesAsync(ct);
        var match = CategoryRules.Match(rules, payee, moneyIn, masker);
        return match is null ? null : new CategoryRuleSuggestion(match.CategoryAccountId, match.MoneyAccountId, match.Id);
    }

    private string MaskPayeeContains(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new LedgerRuleException("Enter payee text for the rule.");
        var masked = masker.Mask(trimmed);
        return masked.Length > CategoryRule.MaxPayeeLength ? masked[..CategoryRule.MaxPayeeLength] : masked;
    }

    private static CategoryRuleDto ToDto(CategoryRule r)
        => new(r.Id, r.SortOrder, r.PayeeContains, r.MoneyIn, r.CategoryAccountId, r.MoneyAccountId, r.Learned, r.CreatedUtc);
}
