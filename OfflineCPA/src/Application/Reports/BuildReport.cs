using System.Globalization;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Reports;

/// <summary>
/// Builds one read-only report from posted ledger lines for a tax year. Reports
/// never read raw imported files. Free text is always masked.
/// </summary>
public sealed class BuildReport(
    ILedgerStore ledger,
    IImportStore imports,
    IBookSettingsStore settings,
    ITaxMapCatalog taxMaps,
    IPiiMasker masker,
    IMileageLogStore mileage,
    IExpenseStore expenses,
    Application.Vendors.Get1099Summary vendor1099)
{
    public async Task<ReportResult> HandleAsync(ReportQuery query, CancellationToken ct = default)
    {
        var from = new DateOnly(query.TaxYear, 1, 1);
        var to = new DateOnly(query.TaxYear, 12, 31);
        var accounts = await ledger.GetAccountsAsync(ct);
        var lines = await ledger.GetLedgerLinesAsync(from, to, ct);
        var warnings = await BuildWarningsAsync(accounts, lines, ct);
        var report = query.Kind switch
        {
            ReportKind.TrialBalance => TrialBalance(query, accounts, lines),
            ReportKind.ProfitAndLoss => ProfitAndLoss(query, accounts, lines),
            ReportKind.BalanceSheet => BalanceSheet(query, accounts, lines),
            ReportKind.GeneralLedger => GeneralLedger(query, accounts, lines),
            ReportKind.TaxLineSummary => await TaxLineSummaryAsync(query, accounts, lines, ct),
            ReportKind.ReceiptsIndex => await ReceiptsIndexAsync(query, ct),
            ReportKind.MileageLog => await MileageLogAsync(query, ct),
            ReportKind.ExpenseList => await ExpenseListAsync(query, accounts, ct),
            ReportKind.Vendor1099Summary => await Vendor1099SummaryAsync(query, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(query), $"Unknown report kind {query.Kind}.")
        };
        return new ReportResult(report, warnings);
    }

    private async Task<IReadOnlyList<string>> BuildWarningsAsync(
        IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines, CancellationToken ct)
    {
        var warnings = new List<string>();
        var imbalance = lines.Sum(l => l.Amount);
        if (imbalance != 0m)
        {
            warnings.Add($"The trial balance does not balance; debits minus credits is {Fmt(imbalance)}.");
        }

        var batches = await imports.GetBatchesAsync(ct);
        var unposted = 0;
        foreach (var batch in batches)
        {
            var rows = await imports.GetRowsAsync(batch.Id, ct);
            unposted += rows.Count(r => r.Status is StagedRowStatus.Pending or StagedRowStatus.Duplicate);
        }
        if (unposted > 0)
        {
            warnings.Add($"{unposted} staged statement row(s) have not been posted to the ledger.");
        }

        var balances = SignedBalances(lines);
        var unreconciled = accounts.Count(a =>
            (a.Type is AccountType.Asset or AccountType.Liability)
            && balances.TryGetValue(a.Id, out var b) && b != 0m);
        if (unreconciled > 0)
        {
            warnings.Add($"{unreconciled} asset/liability account(s) are not reconciled yet; reconciliation arrives with TB-09.");
        }

        return warnings;
    }

    private ReportData TrialBalance(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines)
    {
        var balances = SignedBalances(lines);
        var rows = new List<IReadOnlyList<string>>();
        decimal totalDebit = 0m, totalCredit = 0m;
        foreach (var account in accounts.Where(a => balances.ContainsKey(a.Id)).OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            // The debit/credit split follows the signed amount: positive is a debit, negative a credit.
            var signed = balances[account.Id];
            var debit = signed > 0m ? signed : 0m;
            var credit = signed < 0m ? -signed : 0m;
            totalDebit += debit;
            totalCredit += credit;
            rows.Add(Row(account.Code, account.Name, account.Type.ToString(), Fmt(debit), Fmt(credit)));
        }
        rows.Add(Row(string.Empty, "Total", string.Empty, Fmt(totalDebit), Fmt(totalCredit)));
        return new ReportData("trial-balance", "Trial balance", YearLabel(query.TaxYear),
            Cols("Code", "Name", "Type", "Debit", "Credit"), rows);
    }

    private ReportData ProfitAndLoss(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines)
    {
        var balances = SignedBalances(lines);
        var rows = new List<IReadOnlyList<string>>();
        var revenue = accounts.Where(a => a.Type == AccountType.Revenue && balances.ContainsKey(a.Id))
            .OrderBy(a => a.Code, StringComparer.Ordinal);
        var expenses = accounts.Where(a => a.Type == AccountType.Expense && balances.ContainsKey(a.Id))
            .OrderBy(a => a.Code, StringComparer.Ordinal);
        decimal totalRevenue = 0m, totalExpenses = 0m;
        foreach (var account in revenue)
        {
            var amount = -balances[account.Id];
            totalRevenue += amount;
            rows.Add(Row("Revenue", account.Code, account.Name, Fmt(amount)));
        }
        rows.Add(Row("Revenue", string.Empty, "Total revenue", Fmt(totalRevenue)));
        foreach (var account in expenses)
        {
            var amount = balances[account.Id];
            totalExpenses += amount;
            rows.Add(Row("Expense", account.Code, account.Name, Fmt(amount)));
        }
        rows.Add(Row("Expense", string.Empty, "Total expenses", Fmt(totalExpenses)));
        rows.Add(Row(string.Empty, string.Empty, "Net income", Fmt(totalRevenue - totalExpenses)));
        return new ReportData("profit-and-loss", "Profit and loss", YearLabel(query.TaxYear),
            Cols("Section", "Code", "Name", "Amount"), rows);
    }

    private ReportData BalanceSheet(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines)
    {
        var balances = SignedBalances(lines);
        decimal SectionTotal(AccountType type) => accounts
            .Where(a => a.Type == type && balances.ContainsKey(a.Id))
            .Sum(a => DisplayBalance(a.Type, balances[a.Id]));

        var rows = new List<IReadOnlyList<string>>();
        foreach (var account in accounts.Where(a => a.Type == AccountType.Asset && balances.ContainsKey(a.Id))
                     .OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            rows.Add(Row("Assets", account.Code, account.Name, Fmt(DisplayBalance(account.Type, balances[account.Id]))));
        }
        var totalAssets = SectionTotal(AccountType.Asset);
        rows.Add(Row("Assets", string.Empty, "Total assets", Fmt(totalAssets)));
        foreach (var account in accounts.Where(a => a.Type == AccountType.Liability && balances.ContainsKey(a.Id))
                     .OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            rows.Add(Row("Liabilities", account.Code, account.Name, Fmt(DisplayBalance(account.Type, balances[account.Id]))));
        }
        var totalLiabilities = SectionTotal(AccountType.Liability);
        rows.Add(Row("Liabilities", string.Empty, "Total liabilities", Fmt(totalLiabilities)));
        foreach (var account in accounts.Where(a => a.Type == AccountType.Equity && balances.ContainsKey(a.Id))
                     .OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            rows.Add(Row("Equity", account.Code, account.Name, Fmt(DisplayBalance(account.Type, balances[account.Id]))));
        }
        var netIncome = SectionTotal(AccountType.Revenue) - SectionTotal(AccountType.Expense);
        rows.Add(Row("Equity", string.Empty, "Net income (current year)", Fmt(netIncome)));
        var totalEquity = SectionTotal(AccountType.Equity) + netIncome;
        rows.Add(Row("Equity", string.Empty, "Total equity", Fmt(totalEquity)));
        rows.Add(Row(string.Empty, string.Empty, "Total liabilities and equity", Fmt(totalLiabilities + totalEquity)));
        return new ReportData("balance-sheet", "Balance sheet", YearLabel(query.TaxYear),
            Cols("Section", "Code", "Name", "Amount"), rows);
    }

    private ReportData GeneralLedger(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines)
    {
        var accountById = accounts.ToDictionary(a => a.Id);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var line in lines)
        {
            var account = accountById.GetValueOrDefault(line.AccountId);
            var reference = string.IsNullOrWhiteSpace(line.Reference) ? null : masker.Mask(line.Reference);
            rows.Add(Row(
                line.Date.ToString("yyyy-MM-dd"),
                line.EntryId.ToString(),
                masker.Mask(line.Memo),
                account?.Code ?? line.AccountId.ToString(),
                masker.Mask(account?.Name ?? string.Empty),
                Fmt(line.Amount > 0m ? line.Amount : 0m),
                Fmt(line.Amount < 0m ? -line.Amount : 0m),
                reference ?? string.Empty));
        }
        return new ReportData("general-ledger", "General ledger detail", YearLabel(query.TaxYear),
            Cols("Date", "Entry", "Memo", "Account", "Account name", "Debit", "Credit", "Reference"), rows);
    }

    private async Task<ReportData> TaxLineSummaryAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines, CancellationToken ct)
    {
        var balances = SignedBalances(lines);
        var book = await settings.GetAsync(ct);
        var map = book is null ? null : taxMaps.Find(book.Chart, book.TaxYear);

        var byLine = new Dictionary<string, decimal>();
        foreach (var account in accounts.Where(a =>
                     a.Type is AccountType.Revenue or AccountType.Expense && balances.ContainsKey(a.Id)))
        {
            var lineId = account.TaxLineId ?? (map is not null && map.AccountLines.TryGetValue(account.Code, out var mapped) ? mapped : null);
            if (lineId is null) continue;
            var amount = DisplayBalance(account.Type, balances[account.Id]);
            byLine[lineId] = byLine.TryGetValue(lineId, out var sum) ? sum + amount : amount;
        }

        var rows = new List<IReadOnlyList<string>>();
        decimal total = 0m;
        foreach (var line in byLine.OrderBy(l => l.Key, StringComparer.Ordinal))
        {
            var label = map is not null && map.LineLabels.TryGetValue(line.Key, out var l) ? l : line.Key;
            total += line.Value;
            rows.Add(Row(line.Key, masker.Mask(label), Fmt(line.Value)));
        }
        rows.Add(Row(string.Empty, "Total", Fmt(total)));
        return new ReportData("tax-lines", "Tax-line summary", YearLabel(query.TaxYear),
            Cols("Line", "Label", "Amount"), rows);
    }

    private async Task<ReportData> ReceiptsIndexAsync(ReportQuery query, CancellationToken ct)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var batch in (await imports.GetBatchesAsync(ct)).OrderBy(b => b.CreatedAtUtc))
        {
            var staged = await imports.GetRowsAsync(batch.Id, ct);
            rows.Add(Row(
                batch.DocumentId.ToString(),
                batch.Extension,
                batch.Status.ToString(),
                batch.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                staged.Count.ToString(CultureInfo.InvariantCulture),
                staged.Count(r => r.Status == StagedRowStatus.Posted).ToString(CultureInfo.InvariantCulture)));
        }
        return new ReportData("receipts-index", "Receipts and imported documents index", YearLabel(query.TaxYear),
            Cols("Document", "Type", "Batch status", "Imported at (UTC)", "Rows", "Posted rows"), rows);
    }

    /// <summary>Mileage log by date, with business miles by vehicle and in total, plus total miles for the year (personal trips included). The log is a record; no deduction or rate is computed.</summary>
    private async Task<ReportData> MileageLogAsync(ReportQuery query, CancellationToken ct)
    {
        var from = new DateOnly(query.TaxYear, 1, 1);
        var to = new DateOnly(query.TaxYear, 12, 31);
        var entries = (await mileage.ListAsync(ct)).Where(e => e.Date >= from && e.Date <= to).ToList();
        var rows = new List<IReadOnlyList<string>>();
        decimal total = 0m, totalAll = 0m;
        var byVehicle = new Dictionary<string, decimal>();
        foreach (var e in entries.OrderBy(e => e.Date))
        {
            totalAll += e.Miles;
            if (e.IsPersonal)
            {
                rows.Add(Row(e.Date.ToString("yyyy-MM-dd"), masker.Mask(e.Destination), masker.Mask(e.Purpose),
                    "personal (not business miles)", masker.Mask(e.Vehicle), e.SourcePaperId?.ToString() ?? string.Empty));
                continue;
            }
            total += e.Miles;
            var vehicle = e.Vehicle.Length == 0 ? "(no vehicle named)" : e.Vehicle;
            byVehicle[vehicle] = byVehicle.TryGetValue(vehicle, out var v) ? v + e.Miles : e.Miles;
            rows.Add(Row(e.Date.ToString("yyyy-MM-dd"), masker.Mask(e.Destination), masker.Mask(e.Purpose),
                e.Miles.ToString("0.0", CultureInfo.InvariantCulture), masker.Mask(e.Vehicle),
                e.SourcePaperId?.ToString() ?? string.Empty));
        }
        foreach (var v in byVehicle.OrderByDescending(kv => kv.Value))
            rows.Add(Row(string.Empty, $"Total — {masker.Mask(v.Key)}", string.Empty, v.Value.ToString("0.0", CultureInfo.InvariantCulture), string.Empty, string.Empty));
        rows.Add(Row(string.Empty, "Total business miles", string.Empty, total.ToString("0.0", CultureInfo.InvariantCulture), string.Empty, string.Empty));
        rows.Add(Row(string.Empty, "Total miles for the year", string.Empty, totalAll.ToString("0.0", CultureInfo.InvariantCulture), string.Empty, string.Empty));
        return new ReportData("mileage-log", "Mileage log", YearLabel(query.TaxYear),
            Cols("Date", "Destination", "Business purpose", "Miles", "Vehicle", "Source paper"), rows);
    }

    /// <summary>Expense list by category, with receipt kept yes or no. Free text is masked.</summary>
    private async Task<ReportData> ExpenseListAsync(ReportQuery query, IReadOnlyList<Account> accounts, CancellationToken ct)
    {
        var from = new DateOnly(query.TaxYear, 1, 1);
        var to = new DateOnly(query.TaxYear, 12, 31);
        var accountById = accounts.ToDictionary(a => a.Id);
        var rows = new List<IReadOnlyList<string>>();
        decimal total = 0m;
        foreach (var e in (await expenses.ListAsync(ct)).Where(e => e.Date >= from && e.Date <= to))
        {
            var account = e.CategoryAccountId is { } id && accountById.GetValueOrDefault(id) is { } a
                ? $"{a.Code} {masker.Mask(a.Name)}" : "(no category picked)";
            total += e.Amount;
            rows.Add(Row(e.Date.ToString("yyyy-MM-dd"), masker.Mask(e.PaidTo), masker.Mask(e.Purpose),
                Fmt(e.Amount), account, e.ReceiptKept ? "yes" : "no", e.Status.ToString(),
                e.MatchedStagedRowId?.ToString() ?? e.MatchedEntryId?.ToString() ?? string.Empty));
        }
        rows.Add(Row(string.Empty, "Total", string.Empty, Fmt(total), string.Empty, string.Empty, string.Empty, string.Empty));
        return new ReportData("expense-list", "Expense list", YearLabel(query.TaxYear),
            Cols("Date", "Paid to", "Business purpose", "Amount", "Category", "Receipt kept", "Status", "Matched line"), rows);
    }

    /// <summary>The 1099 vendor summary by tax year. Tax IDs are last four only; recordkeeping support only, not tax advice.</summary>
    private async Task<ReportData> Vendor1099SummaryAsync(ReportQuery query, CancellationToken ct)
    {
        var summary = await vendor1099.HandleAsync(query.TaxYear, ct);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var vendor in summary.Vendors)
        {
            rows.Add(Row(vendor.Name, vendor.TaxId, Fmt(vendor.PaidTotal), Fmt(vendor.CardTotal), vendor.Status ?? string.Empty));
        }

        return new ReportData("vendor-1099-summary", "1099 vendor summary", YearLabel(query.TaxYear),
            Cols("Vendor", "Tax ID", $"Paid in {query.TaxYear}", "Paid by card", "1099"), rows);
    }

    private static Dictionary<Guid, decimal> SignedBalances(IReadOnlyList<LedgerLine> lines) =>
        lines.GroupBy(l => l.AccountId).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));

    /// <summary>Debit-positive balance for asset and expense accounts; credit-positive negated for the rest.</summary>
    private static decimal DisplayBalance(AccountType type, decimal signed) =>
        type is AccountType.Liability or AccountType.Equity or AccountType.Revenue ? -signed : signed;

    private static string YearLabel(int taxYear) => $"Tax year {taxYear} (recordkeeping support only; not tax or legal advice)";

    private static string Fmt(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static IReadOnlyList<string> Cols(params string[] columns) => columns;

    private static IReadOnlyList<string> Row(params string[] cells) => cells;
}
