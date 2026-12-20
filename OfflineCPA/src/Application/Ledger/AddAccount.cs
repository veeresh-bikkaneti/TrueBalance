using Application.Charts;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record AddAccountCommand(string? Code, string? Name, string? Type, string? TaxLineId);

/// <summary>
/// Adds one account. Codes and names are unique, and nothing that a spreadsheet would read as a
/// formula gets in, because account names travel into the CSV exports.
/// </summary>
public sealed class AddAccount(IChartStore chart, IPiiMasker masker, GetActiveTaxMap taxMap)
{
    public async Task<ChartAccountDto> HandleAsync(AddAccountCommand command, CancellationToken ct = default)
    {
        var code = (command.Code ?? "").Trim();
        if (code.Length is < 3 or > 6 || !code.All(char.IsAsciiDigit))
            throw new LedgerRuleException("An account code is 3 to 6 digits.");

        var name = Text(command.Name, 150, "name") ?? throw new LedgerRuleException("Give the account a name.");
        var taxLine = Text(command.TaxLineId, 20, "tax line");

        var typeName = (command.Type ?? "").Trim();
        if (!Enum.GetNames<AccountType>().Contains(typeName))
            throw new LedgerRuleException("Pick an account type.");

        // Income and expense with no line, or a mistyped one, would silently drop off the tax-line summary.
        if (await taxMap.ExecuteAsync(ct) is { } map)
        {
            if (taxLine is null && typeName is nameof(AccountType.Revenue) or nameof(AccountType.Expense))
                throw new LedgerRuleException("Pick a tax line for an income or expense account.");
            if (taxLine is not null && !map.LineIds.Contains(taxLine))
                throw new LedgerRuleException("That tax line is not on this year's form. Pick one from the list.");
        }

        var accounts = await chart.ListAsync(ct);
        if (accounts.FirstOrDefault(a => a.Code == code) is { } sameCode)
            throw new LedgerRuleException($"Code {code} is already used by {sameCode.Name}. Pick another code.");
        if (accounts.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new LedgerRuleException("An account with that name is already in the chart. Pick another name.");

        var account = new Account { Code = code, Name = name, Type = Enum.Parse<AccountType>(typeName), TaxLineId = taxLine };
        await chart.AddAsync(account, ct);
        return new ChartAccountDto(account.Id, account.Code, account.Name, account.Type, account.IsActive, account.Kind);
    }

    private string? Text(string? value, int max, string label)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return null;
        if ("=+-@".Contains(text[0]))
            throw new LedgerRuleException($"The {label} cannot start with =, +, - or @.");
        var masked = masker.Mask(text);
        return masked.Length <= max ? masked : throw new LedgerRuleException($"The {label} is longer than {max} characters.");
    }
}
