using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Payroll;

/// <summary>One withholding line as the screen sends it. The label is masked before it is stored.</summary>
public sealed record PostPayrollWithholding(Guid AccountId, string Label, decimal Amount);

/// <summary>
/// A pay period, its gross and net figures, and the accounts the entry uses. The person picks every
/// account; nothing is guessed from a name.
/// </summary>
public sealed record PostPayrollCommand(
    DateOnly PeriodStart, DateOnly PeriodEnd, decimal Gross, decimal Net,
    Guid WageAccountId, Guid NetAccountId, IReadOnlyList<PostPayrollWithholding> Withholdings, string LocalUserId);

public sealed record PostPayrollResult(Guid PayrollId, Guid EntryId, decimal Gross, decimal Net, decimal Withheld);

/// <summary>
/// Records one payroll period and posts it as a balanced journal entry through the ledger use cases:
/// gross is debited to the wage expense account, net pay and every withholding line are credited to
/// their own accounts. That is what books pay gross to net instead of a single net figure.
/// </summary>
public sealed class PostPayroll(
    IPayrollStore payroll, ILedgerStore ledger, IPiiMasker masker, IClock clock, IDomainEventDispatcher dispatcher)
{
    public async Task<PostPayrollResult> HandleAsync(PostPayrollCommand command, CancellationToken ct = default)
    {
        await ledger.EnsureOpenForDateAsync(command.PeriodEnd, ct);
        var accounts = await ledger.GetAccountsAsync(ct);
        var wageAccount = Require(accounts, command.WageAccountId, AccountType.Expense, "gross pay needs");
        var netAccount = Require(accounts, command.NetAccountId, AccountType.Asset, "net pay comes out of");

        var lines = new List<PayrollWithholdingLine>();
        foreach (var withholding in command.Withholdings ?? Array.Empty<PostPayrollWithholding>())
        {
            var account = Require(accounts, withholding.AccountId, AccountType.Liability, "a withholding line needs");
            lines.Add(PayrollWithholdingLine.Create(account.Id, masker.Mask(withholding.Label ?? string.Empty),
                withholding.Amount));
        }

        // Refuses a negative or unbalanced record before any entry is written.
        var record = PayrollRecord.Create(command.PeriodStart, command.PeriodEnd, command.Gross, command.Net,
            wageAccount.Id, netAccount.Id, lines, clock.UtcNow);

        var memo = masker.Mask($"Payroll {record.PeriodStart:yyyy-MM-dd} to {record.PeriodEnd:yyyy-MM-dd}");
        var postings = new List<DraftPostingLine> { new(record.WageAccountId, record.Gross, memo) };
        postings.Add(new DraftPostingLine(record.NetAccountId, -record.Net, memo));
        postings.AddRange(record.Withholdings.Select(l => new DraftPostingLine(l.AccountId, -l.Amount, l.Label)));

        // The pay date is the last day of the period, so the entry lands in the period that covers it.
        var entryId = await new CreateDraftEntry(ledger, clock, masker, dispatcher).HandleAsync(
            new CreateDraftEntryCommand(record.PeriodEnd, memo, Guid.Empty, postings, command.LocalUserId), ct);
        await new PostEntry(ledger, clock, masker, dispatcher).HandleAsync(new PostEntryCommand(entryId, command.LocalUserId), ct);

        record.MarkPosted(entryId, clock.UtcNow);
        await payroll.AddAsync(record, ct);
        await payroll.SaveChangesAsync(ct);
        return new PostPayrollResult(record.Id, entryId, record.Gross, record.Net, record.Withheld);
    }

    /// <summary>The account must be on file, active, and the type this side of the entry needs.</summary>
    private static Account Require(IReadOnlyList<Account> accounts, Guid accountId, AccountType type, string needed)
    {
        var account = accounts.FirstOrDefault(a => a.Id == accountId)
            ?? throw new LedgerRuleException("That account is not in your chart.");
        if (!account.IsActive)
            throw new LedgerRuleException("That account is not active, so the payroll entry cannot use it.");
        if (account.Type != type)
            throw new LedgerRuleException(
                $"That account is not {Article(type)} {type.ToString().ToLowerInvariant()} account, which is what {needed}.");
        return account;
    }

    /// <summary>Expense and asset start with a vowel sound, so they take "an".</summary>
    private static string Article(AccountType type) => type is AccountType.Expense or AccountType.Asset ? "an" : "a";
}

public sealed record PayrollWithholdingDto(Guid AccountId, string Label, decimal Amount);

public sealed record PayrollRecordDto(
    Guid Id, DateOnly PeriodStart, DateOnly PeriodEnd, decimal Gross, decimal Net, decimal Withheld,
    IReadOnlyList<PayrollWithholdingDto> Withholdings, Guid? PostedEntryId);

/// <summary>Every payroll period on file, newest first, for the payroll screen.</summary>
public sealed class GetPayrollRecords(IPayrollStore payroll)
{
    public async Task<IReadOnlyList<PayrollRecordDto>> HandleAsync(CancellationToken ct = default)
    {
        var records = await payroll.ListAsync(ct);
        return records
            .OrderByDescending(r => r.PeriodEnd)
            .Select(r => new PayrollRecordDto(r.Id, r.PeriodStart, r.PeriodEnd, r.Gross, r.Net, r.Withheld,
                r.Withholdings.Select(l => new PayrollWithholdingDto(l.AccountId, l.Label, l.Amount)).ToList(),
                r.PostedEntryId))
            .ToList();
    }
}
