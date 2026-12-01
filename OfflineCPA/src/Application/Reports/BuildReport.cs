using System.Globalization;
using Application.Charts;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Reports;

/// <summary>
/// Builds one read-only report from posted ledger entries for a tax year. Reports
/// never read raw imported files. Free text is masked unless the caller opted in
/// to full values for a single export.
/// </summary>
public sealed class BuildReport(
    ILedgerStore ledger,
    IImportStore imports,
    IBookSettingsStore settings,
    ITaxMapCatalog taxMaps,
    IPiiMasker masker)
{
    public async Task<ReportResult> HandleAsync(ReportQuery query, CancellationToken ct = default)
    {
        var from = new DateOnly(query.TaxYear, 1, 1);
        var to = new DateOnly(query.TaxYear, 12, 31);
        var accounts = await ledger.GetAccountsAsync(ct);
        var entries = await ledger.GetPostedEntriesAsync(from, to, ct);
        var warnings = await BuildWarningsAsync(accounts, entries, ct);
        var report = query.Kind switch
        {
            ReportKind.TrialBalance => TrialBalance(query, accounts, entries),
            ReportKind.ProfitAndLoss => ProfitAndLoss(query, accounts, entries),
            ReportKind.BalanceSheet => BalanceSheet(query, accounts, entries),
            ReportKind.GeneralLedger => GeneralLedger(query, entries),
            ReportKind.TaxLineSummary => await TaxLineSummaryAsync(query, accounts, entries, ct),
            ReportKind.Vendor1099Summary => await Vendor1099SummaryAsync(query, accounts, entries, ct),
            ReportKind.ReceiptsIndex => await ReceiptsIndexAsync(query, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(query), $"Unknown report kind {query.Kind}.")
        };
        return new ReportResult(report, warnings);
    }

    private async Task<IReadOnlyList<string>> BuildWarningsAsync(
        IReadOnlyList<Account> accounts, IReadOnlyList<JournalEntry> entries, CancellationToken ct)
    {
        var warnings = new List<string>();
        var imbalance = entries.SelectMany(e => e.Postings).Sum(p => p.Amount);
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

        var balances = SignedBalances(entries);
        var unreconciled = accounts.Count(a =>
            (a.Type is AccountType.Asset or AccountType.Liability)
            && balances.TryGetValue(a.Id, out var b) && b != 0m);
        if (unreconciled > 0)
        {
            warnings.Add($"{unreconciled} asset/liability account(s) are not reconciled yet; reconciliation arrives with TB-09.");
        }

        return warnings;
    }

    private ReportData TrialBalance(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<JournalEntry> entries)
    {
        var balances = SignedBalances(entries);
        var rows = new List<IReadOnlyList<string>>();
        decimal totalDebit = 0m, totalCredit = 0m;
        foreach (var account in accounts.Where(a => balances.ContainsKey(a.Id)).OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            var display = DisplayBalance(account.Type, balances[account.Id]);
            var debit = display > 0m ? display : 0m;
            var credit = display < 0m ? -display : 0m;
            totalDebit += debit;
            totalCredit += credit;
            rows.Add(Row(account.Code, account.Name, account.Type.ToString(), Fmt(debit), Fmt(credit)));
        }
        rows.Add(Row(string.Empty, "Total", string.Empty, Fmt(totalDebit), Fmt(totalCredit)));
        return new ReportData("trial-balance", "Trial balance", YearLabel(query.TaxYear),
            Cols("Code", "Name", "Type", "Debit", "Credit"), rows);
    }

    private ReportData ProfitAndLoss(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<JournalEntry> entries)
    {
        var balances = SignedBalances(entries);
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

    private ReportData BalanceSheet(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<JournalEntry> entries)
    {
        var balances = SignedBalances(entries);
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

    private ReportData GeneralLedger(ReportQuery query, IReadOnlyList<JournalEntry> entries)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var entry in entries.OrderBy(e => e.Date).ThenBy(e => e.Id))
        {
            foreach (var posting in entry.Postings.OrderBy(p => p.AccountId))
            {
                var account = posting.Account;
                var code = account?.Code ?? posting.AccountId.ToString();
                var name = account?.Name ?? string.Empty;
                rows.Add(Row(
                    entry.Date.ToString("yyyy-MM-dd"),
                    entry.Id.ToString(),
                    Text(query, entry.Memo),
                    code,
                    Text(query, name),
                    Fmt(posting.Amount > 0m ? posting.Amount : 0m),
                    Fmt(posting.Amount < 0m ? -posting.Amount : 0m)));
            }
        }
        return new ReportData("general-ledger", "General ledger detail", YearLabel(query.TaxYear),
            Cols("Date", "Entry", "Memo", "Account", "Account name", "Debit", "Credit"), rows);
    }

    private async Task<ReportData> TaxLineSummaryAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<JournalEntry> entries, CancellationToken ct)
    {
        var balances = SignedBalances(entries);
        var book = await settings.GetAsync(ct);
        var map = book is null ? null : taxMaps.Find(book.Chart, book.TaxYear);

        var byLine = new Dictionary<string, decimal>();
        foreach (var account in accounts.Where(a =>
                     a.Type is AccountType.Revenue or AccountType.Expense && balances.ContainsKey(a.Id)))
        {
            var lineId = account.TaxLineId ?? (map is not null && map.AccountLines.TryGetValue(account.Code, out var mapped) ? mapped : null);
            if (lineId is null) continue;
            byLine[lineId] = byLine.TryGetValue(lineId, out var sum) ? sum + DisplayBalance(account.Type, balances[account.Id]) : DisplayBalance(account.Type, balances[account.Id]);
        }

        var rows = new List<IReadOnlyList<string>>();
        decimal total = 0m;
        foreach (var line in byLine.OrderBy(l => l.Key, StringComparer.Ordinal))
        {
            var label = map is not null && map.LineLabels.TryGetValue(line.Key, out var l) ? l : line.Key;
            total += line.Value;
            rows.Add(Row(line.Key, Text(query, label), Fmt(line.Value)));
        }
        rows.Add(Row(string.Empty, "Total", Fmt(total)));
        return new ReportData("tax-lines", "Tax-line summary", YearLabel(query.TaxYear),
            Cols("Line", "Label", "Amount"), rows);
    }

    private async Task<ReportData> Vendor1099SummaryAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<JournalEntry> entries, CancellationToken ct)
    {
        var expenseIds = accounts.Where(a => a.Type == AccountType.Expense).Select(a => a.Id).ToHashSet();
        var threshold = taxMaps.Form1099Threshold(query.TaxYear);
        var byVendor = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var paid = entry.Postings.Where(p => expenseIds.Contains(p.AccountId)).Sum(p => p.Amount);
            if (paid == 0m) continue;
            var vendor = entry.Memo;
            byVendor[vendor] = byVendor.TryGetValue(vendor, out var sum) ? sum + paid : paid;
        }

        var rows = new List<IReadOnlyList<string>>();
        foreach (var vendor in byVendor.OrderByDescending(v => v.Value).ThenBy(v => v.Key, StringComparer.Ordinal))
        {
            rows.Add(Row(Text(query, vendor.Key), Fmt(vendor.Value), vendor.Value >= threshold ? "Yes" : "No"));
        }
        return new ReportData("1099-summary", "1099 vendor summary", YearLabel(query.TaxYear),
            Cols("Vendor", "Total paid", $"Form 1099 reportable (>= {Fmt(threshold)})"), rows);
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

    private static Dictionary<Guid, decimal> SignedBalances(IReadOnlyList<JournalEntry> entries) =>
        entries.SelectMany(e => e.Postings)
            .GroupBy(p => p.AccountId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));

    /// <summary>Debit-positive balance for asset and expense accounts; credit-positive negated for the rest.</summary>
    private static decimal DisplayBalance(AccountType type, decimal signed) =>
        type is AccountType.Liability or AccountType.Equity or AccountType.Revenue ? -signed : signed;

    private string Text(ReportQuery query, string value) => query.IncludeFullTin ? value : masker.Mask(value);

    private static string YearLabel(int taxYear) => $"Tax year {taxYear} (recordkeeping support only; not tax or legal advice)";

    private static string Fmt(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static IReadOnlyList<string> Cols(params string[] columns) => columns;

    private static IReadOnlyList<string> Row(params string[] cells) => cells;
}
