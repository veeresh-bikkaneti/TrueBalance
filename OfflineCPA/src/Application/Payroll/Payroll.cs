using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Payroll;

/// <summary>One withholding line as the screen sends it. The label is masked before it is stored.</summary>
public sealed record PostPayrollWithholding(Guid AccountId, string Label, decimal Amount, PayrollTaxType? TaxType,
    PayrollSide? Side, Guid? ExpenseAccountId);

/// <summary>
/// One person's payroll run. <c>PayDate</c> defaults to the period end. The W-2 boxes default to gross. Every account is
/// picked by the person; nothing is guessed from a name.
/// </summary>
public sealed record PostPayrollCommand(
    DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly? PayDate, string? PersonLabel, decimal Gross, decimal Net,
    Guid WageAccountId, Guid NetAccountId, IReadOnlyList<PostPayrollWithholding> Withholdings,
    decimal? Box1Wages, decimal? Box3Wages, decimal? Box5Wages, string LocalUserId);

public sealed record PostPayrollResult(Guid PayrollId, Guid EntryId, decimal Gross, decimal Net, decimal Withheld, decimal EmployerTax);

/// <summary>
/// Records one payroll run and posts it as one balanced journal entry: gross is debited to the wage expense account; net
/// pay and each employee line are credited; each employer line debits its expense account and credits its payable. The
/// record and the entry are saved in one transaction, so a refusal leaves neither behind.
/// </summary>
public sealed class PostPayroll(
    IPayrollStore payroll, ILedgerStore ledger, IBookLinkStore links, IPiiMasker masker, IClock clock,
    IDomainEventDispatcher dispatcher)
{
    public async Task<PostPayrollResult> HandleAsync(PostPayrollCommand command, CancellationToken ct = default)
    {
        // BG-376: the lock check stays outside the transaction lambda, where the lock-guard walk can see it.
        await ledger.EnsureOpenForDateAsync(command.PayDate ?? command.PeriodEnd, ct);
        return await links.InTransactionAsync(async () =>
        {
            var payDate = command.PayDate ?? command.PeriodEnd;
            var accounts = await ledger.GetAccountsAsync(ct);
            var wageAccount = Require(accounts, command.WageAccountId, AccountType.Expense, "gross pay needs");
            var netAccount = Require(accounts, command.NetAccountId, AccountType.Asset, "net pay comes out of");

            var lines = new List<PayrollWithholdingLine>();
            foreach (var withholding in command.Withholdings ?? Array.Empty<PostPayrollWithholding>())
            {
                var account = Require(accounts, withholding.AccountId, AccountType.Liability, "a withholding line needs");
                var expenseId = withholding.Side == PayrollSide.Employer ? withholding.ExpenseAccountId : null;
                if (expenseId is { } expense)
                    Require(accounts, expense, AccountType.Expense, "an employer tax line needs");
                lines.Add(PayrollWithholdingLine.Create(account.Id, masker.Mask(withholding.Label ?? string.Empty), withholding.Amount,
                    withholding.TaxType, withholding.Side, expenseId));
            }

            var person = string.IsNullOrWhiteSpace(command.PersonLabel) ? null : masker.Mask(command.PersonLabel.Trim());
            // Refuses a negative, unbalanced or unnamed record before any entry is written.
            var record = PayrollRecord.Create(command.PeriodStart, command.PeriodEnd, payDate, person, command.Gross, command.Net,
                wageAccount.Id, netAccount.Id, lines, clock.UtcNow, command.Box1Wages, command.Box3Wages, command.Box5Wages);

            var memo = masker.Mask($"Payroll {record.PeriodStart:yyyy-MM-dd} to {record.PeriodEnd:yyyy-MM-dd}");
            var postings = new List<DraftPostingLine>
            {
                new(record.WageAccountId, record.Gross, memo),
                new(record.NetAccountId, -record.Net, memo)
            };
            foreach (var line in record.Withholdings)
            {
                if (line.Side == PayrollSide.Employer)
                {
                    postings.Add(new DraftPostingLine(line.ExpenseAccountId!.Value, line.Amount, line.Label));
                }
                postings.Add(new DraftPostingLine(line.AccountId, -line.Amount, line.Label));
            }

            var entryId = await new CreateDraftEntry(ledger, clock, masker, dispatcher).HandleAsync(
                new CreateDraftEntryCommand(payDate, memo, Guid.Empty, postings, command.LocalUserId), ct);
            await new PostEntry(ledger, clock, masker, dispatcher).HandleAsync(new PostEntryCommand(entryId, command.LocalUserId), ct);

            record.MarkPosted(entryId, clock.UtcNow);
            await payroll.AddAsync(record, ct);
            await payroll.SaveChangesAsync(ct);
            return new PostPayrollResult(record.Id, entryId, record.Gross, record.Net, record.Withheld, record.EmployerTax);
        }, ct);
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

public sealed record PayrollWithholdingDto(Guid AccountId, string Label, decimal Amount, PayrollTaxType? TaxType,
    PayrollSide? Side, Guid? ExpenseAccountId);

public sealed record PayrollRecordDto(
    Guid Id, DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly PayDate, string? PersonLabel, decimal Gross, decimal Net,
    decimal Withheld, decimal EmployerTax, decimal? Box1Wages, decimal? Box3Wages, decimal? Box5Wages, bool NeedsDetails,
    bool Reversed, IReadOnlyList<PayrollWithholdingDto> Withholdings, Guid? PostedEntryId);

/// <summary>Every payroll run on file, newest pay date first. A reversed run is listed, marked Reversed, and left out of totals.</summary>
public sealed class GetPayrollRecords(IPayrollStore payroll, FlowEntryReads entries)
{
    public async Task<IReadOnlyList<PayrollRecordDto>> HandleAsync(CancellationToken ct = default)
    {
        var live = (await PayrollRuns.LiveAsync(payroll, entries, ct)).Select(r => r.Id).ToHashSet();
        var records = await payroll.ListAsync(ct);
        return records
            .OrderByDescending(r => r.EffectivePayDate)
            .Select(r => new PayrollRecordDto(r.Id, r.PeriodStart, r.PeriodEnd, r.EffectivePayDate, r.PersonLabel, r.Gross, r.Net,
                r.Withheld, r.EmployerTax, r.Box1Wages, r.Box3Wages, r.Box5Wages, r.NeedsDetails,
                r.PostedEntryId is not null && !live.Contains(r.Id),
                r.Withholdings.Select(l => new PayrollWithholdingDto(l.AccountId, l.Label, l.Amount, l.TaxType, l.Side, l.ExpenseAccountId))
                    .ToList(),
                r.PostedEntryId))
            .ToList();
    }
}
