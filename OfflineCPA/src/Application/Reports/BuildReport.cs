using System.Globalization;
using Application.Interfaces;
using Application.Ledger;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;

namespace Application.Reports;

/// <summary>
/// Builds one read-only report from posted ledger lines. A year, month, quarter
/// or custom range limits the activity. The balance sheet and trial balance still
/// carry every posted entry from before the start date. Reports never read raw
/// imported files and never post. Free text is always masked.
/// </summary>
public sealed class BuildReport(
    ILedgerStore ledger,
    IImportStore imports,
    IBookSettingsStore settings,
    ITaxMapCatalog taxMaps,
    IPiiMasker masker,
    IMileageLogStore mileage,
    IExpenseStore expenses,
    Get1099Summary vendor1099)
{
    public async Task<ReportResult> HandleAsync(ReportQuery query, CancellationToken ct = default)
    {
        var range = query.Range;
        var accounts = await ledger.GetAccountsAsync(ct);
        // One read through the end date. Activity reports use the range; the balance
        // sheet and trial balance also keep everything dated before the start.
        var throughEnd = await ledger.GetLedgerLinesAsync(DateOnly.MinValue, range.To, ct);
        var lines = throughEnd.Where(l => l.Date >= range.From).ToList();
        var warnings = await BuildWarningsAsync(accounts, lines, ct);
        var book = await settings.GetAsync(ct);
        var carry = CarryBalances(accounts, throughEnd, range, book?.Chart);
        var report = query.Kind switch
        {
            ReportKind.TrialBalance => TrialBalance(query, accounts, carry),
            ReportKind.ProfitAndLoss => ProfitAndLoss(query, accounts, lines),
            ReportKind.BalanceSheet => BalanceSheet(query, accounts, carry),
            ReportKind.GeneralLedger => GeneralLedger(query, accounts, lines),
            ReportKind.TaxLineSummary => await TaxLineSummaryAsync(query, accounts, lines, ct),
            ReportKind.ScheduleCMap => await ScheduleCMapAsync(query, accounts, lines, ct),
            ReportKind.ReceiptsIndex => await ReceiptsIndexAsync(query, ct),
            ReportKind.MileageLog => await MileageLogAsync(query, ct),
            ReportKind.ExpenseList => await ExpenseListAsync(query, accounts, ct),
            ReportKind.Vendor1099Summary => await Vendor1099SummaryAsync(query, ct),
            ReportKind.EventLog => await EventLogAsync(query, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(query), $"Unknown report kind {query.Kind}.")
        };
        // The basis is a recordkeeping label only; it is stated on the report and never changes a number.
        var basis = string.IsNullOrWhiteSpace(book?.AccountingBasis) ? "cash" : book.AccountingBasis;
        return new ReportResult(report with { PeriodLabel = $"{report.PeriodLabel}, {basis} basis" }, warnings, basis);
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
            // One notice for the whole book. There is no reconciliation record yet, so a per-account count would only repeat itself.
            warnings.Add("Asset and liability accounts are not reconciled to statements yet; reconciliation arrives with TB-09.");
        }

        return warnings;
    }

    private ReportData TrialBalance(ReportQuery query, IReadOnlyList<Account> accounts, Carry carry)
    {
        var rows = new List<IReadOnlyList<string>>();
        decimal totalDebit = 0m, totalCredit = 0m, totalOpen = 0m;
        foreach (var account in accounts.Where(a => Live(carry, a.Id)).OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            // Debit and credit are the balance at the end of the range. Opening is everything before the start.
            var signed = Signed(carry.Ending, account.Id);
            var debit = signed > 0m ? signed : 0m;
            var credit = signed < 0m ? -signed : 0m;
            var opening = Signed(carry.Opening, account.Id);
            totalDebit += debit;
            totalCredit += credit;
            totalOpen += opening;
            rows.Add(Row(account.Code, account.Name, account.Type.ToString(), Fmt(debit), Fmt(credit), Fmt(opening)));
        }

        if (carry.RollAccountId is null && (carry.PriorEndSigned != 0m || carry.PriorOpenSigned != 0m))
        {
            var signed = carry.PriorEndSigned;
            var debit = signed > 0m ? signed : 0m;
            var credit = signed < 0m ? -signed : 0m;
            totalDebit += debit;
            totalCredit += credit;
            totalOpen += carry.PriorOpenSigned;
            rows.Add(Row(string.Empty, "Retained earnings", AccountType.Equity.ToString(), Fmt(debit), Fmt(credit), Fmt(carry.PriorOpenSigned)));
        }

        AddBucket(UncategorizedAssetId, "Uncategorized assets", AccountType.Asset);
        AddBucket(UncategorizedIncomeId, "Uncategorized income", AccountType.Revenue);
        rows.Add(Row(string.Empty, "Total", string.Empty, Fmt(totalDebit), Fmt(totalCredit), Fmt(totalOpen)));
        return new ReportData("trial-balance", "Trial balance", PeriodLabel(query),
            Cols("Code", "Name", "Type", "Debit", "Credit", "Opening"), rows);

        void AddBucket(Guid id, string name, AccountType type)
        {
            if (!carry.Opening.ContainsKey(id) && !carry.Ending.ContainsKey(id))
                return;
            var signed = Signed(carry.Ending, id);
            var bucketDebit = signed > 0m ? signed : 0m;
            var bucketCredit = signed < 0m ? -signed : 0m;
            var opening = Signed(carry.Opening, id);
            totalDebit += bucketDebit;
            totalCredit += bucketCredit;
            totalOpen += opening;
            rows.Add(Row(string.Empty, name, type.ToString(), Fmt(bucketDebit), Fmt(bucketCredit), Fmt(opening)));
        }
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
        var uncategorizedIncome = UncategorizedIncome(accounts, lines);
        if (uncategorizedIncome != 0m)
        {
            totalRevenue += uncategorizedIncome;
            rows.Add(Row("Revenue", string.Empty, "Uncategorized income", Fmt(uncategorizedIncome)));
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
        return new ReportData("profit-and-loss", "Profit and loss", PeriodLabel(query),
            Cols("Section", "Code", "Name", "Amount"), rows);
    }

    private ReportData BalanceSheet(ReportQuery query, IReadOnlyList<Account> accounts, Carry carry)
    {
        decimal End(Account account) => DisplayBalance(account.Type, Signed(carry.Ending, account.Id));
        decimal Open(Account account) => DisplayBalance(account.Type, Signed(carry.Opening, account.Id));
        decimal SectionEnd(AccountType type) => accounts.Where(a => a.Type == type).Sum(End);
        decimal SectionOpen(AccountType type) => accounts.Where(a => a.Type == type).Sum(Open);

        var rows = new List<IReadOnlyList<string>>();
        void AddAccounts(string section, AccountType type)
        {
            foreach (var account in accounts.Where(a => a.Type == type && Live(carry, a.Id)).OrderBy(a => a.Code, StringComparer.Ordinal))
            {
                rows.Add(Row(section, account.Code, account.Name, Fmt(End(account)), Fmt(Open(account))));
            }
        }

        AddAccounts("Assets", AccountType.Asset);
        var uncategorizedAssets = Signed(carry.Ending, UncategorizedAssetId);
        var openUncategorizedAssets = Signed(carry.Opening, UncategorizedAssetId);
        if (uncategorizedAssets != 0m || openUncategorizedAssets != 0m)
            rows.Add(Row("Assets", string.Empty, "Uncategorized assets", Fmt(uncategorizedAssets), Fmt(openUncategorizedAssets)));
        var totalAssets = SectionEnd(AccountType.Asset) + uncategorizedAssets;
        var openAssets = SectionOpen(AccountType.Asset) + openUncategorizedAssets;
        rows.Add(Row("Assets", string.Empty, "Total assets", Fmt(totalAssets), Fmt(openAssets)));
        AddAccounts("Liabilities", AccountType.Liability);
        var totalLiabilities = SectionEnd(AccountType.Liability);
        var openLiabilities = SectionOpen(AccountType.Liability);
        rows.Add(Row("Liabilities", string.Empty, "Total liabilities", Fmt(totalLiabilities), Fmt(openLiabilities)));
        AddAccounts("Equity", AccountType.Equity);
        decimal extraEnd = 0m, extraOpen = 0m;
        if (carry.RollAccountId is null && (carry.PriorEndSigned != 0m || carry.PriorOpenSigned != 0m))
        {
            extraEnd = DisplayBalance(AccountType.Equity, carry.PriorEndSigned);
            extraOpen = DisplayBalance(AccountType.Equity, carry.PriorOpenSigned);
            rows.Add(Row("Equity", string.Empty, "Retained earnings", Fmt(extraEnd), Fmt(extraOpen)));
        }

        rows.Add(Row("Equity", string.Empty, "Net income (current year)", Fmt(carry.NetIncomeEnding), Fmt(carry.NetIncomeOpening)));
        var totalEquity = SectionEnd(AccountType.Equity) + extraEnd + carry.NetIncomeEnding;
        var openEquity = SectionOpen(AccountType.Equity) + extraOpen + carry.NetIncomeOpening;
        rows.Add(Row("Equity", string.Empty, "Total equity", Fmt(totalEquity), Fmt(openEquity)));
        rows.Add(Row(string.Empty, string.Empty, "Total liabilities and equity", Fmt(totalLiabilities + totalEquity), Fmt(openLiabilities + openEquity)));
        return new ReportData("balance-sheet", "Balance sheet", PeriodLabel(query),
            Cols("Section", "Code", "Name", "Amount", "Opening"), rows);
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
                reference ?? string.Empty,
                line.Status == JournalEntryStatus.Reversed ? "Reversed" : "Posted",
                line.ReversesEntryId?.ToString() ?? string.Empty));
        }
        return new ReportData("general-ledger", "General ledger detail", PeriodLabel(query),
            Cols("Date", "Entry", "Memo", "Account", "Account name", "Debit", "Credit", "Reference", "Status", "Reverses"), rows);
    }

    private async Task<ReportData> TaxLineSummaryAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines, CancellationToken ct)
    {
        var balances = SignedBalances(lines);
        var book = await settings.GetAsync(ct);
        // The year asked for, not the year saved in the book settings.
        var map = book is null ? null : taxMaps.Find(book.Chart, query.TaxYear);

        // Meals are recorded at 100% in the ledger; the deductible share is half (IRS Pub 463, Schedule C line 24b).
        var byLine = new Dictionary<string, (decimal Deductible, decimal MealsGross)>();
        decimal totalIncome = 0m, totalExpenses = 0m, unmappedIncome = 0m, unmappedExpenses = 0m;
        foreach (var account in accounts.Where(a =>
                     a.Type is AccountType.Revenue or AccountType.Expense && balances.ContainsKey(a.Id)))
        {
            var lineId = account.TaxLineId ?? (map is not null && map.AccountLines.TryGetValue(account.Code, out var mapped) ? mapped : null);
            var amount = DisplayBalance(account.Type, balances[account.Id]);
            var meals = account is { Type: AccountType.Expense, IsMeals: true };
            if (lineId is null)
            {
                // Kept apart from the tax-line totals so the two numbers never look like the profit and loss.
                if (account.Type == AccountType.Revenue) unmappedIncome += amount; else unmappedExpenses += amount;
                continue;
            }
            var deductible = meals ? Math.Round(amount * MealsDeductibleShare, 2, MidpointRounding.AwayFromZero) : amount;
            if (account.Type == AccountType.Revenue) totalIncome += deductible; else totalExpenses += deductible;
            var previous = byLine.GetValueOrDefault(lineId);
            byLine[lineId] = (previous.Deductible + deductible, previous.MealsGross + (meals ? amount : 0m));
        }

        var rows = new List<IReadOnlyList<string>>();
        foreach (var line in byLine.OrderBy(l => l.Key, StringComparer.Ordinal))
        {
            var label = masker.Mask(map is not null && map.LineLabels.TryGetValue(line.Key, out var l) ? l : line.Key);
            if (line.Value.MealsGross != 0m)
                label += $" (meals recorded {Fmt(line.Value.MealsGross)}; only 50% is deductible, IRS Pub 463; preparer to confirm)";
            rows.Add(Row(line.Key, label, Fmt(line.Value.Deductible)));
        }
        rows.Add(Row(string.Empty, "Total income (tax lines only)", Fmt(totalIncome)));
        rows.Add(Row(string.Empty, "Total expenses (tax lines only, deductible share)", Fmt(totalExpenses)));
        if (unmappedIncome != 0m)
            rows.Add(Row(string.Empty, "Income not on a tax line", Fmt(unmappedIncome)));
        if (unmappedExpenses != 0m)
            rows.Add(Row(string.Empty, "Expenses not on a tax line (not deductible until mapped)", Fmt(unmappedExpenses)));
        rows.Add(Row(string.Empty, "Net income (tax lines only)", Fmt(totalIncome - totalExpenses)));
        return new ReportData("tax-lines", "Tax-line summary", PeriodLabel(query),
            Cols("Line", "Label", "Amount"), rows);
    }

    private async Task<ReportData> ScheduleCMapAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines, CancellationToken ct)
    {
        var balances = SignedBalances(lines);
        var book = await settings.GetAsync(ct);
        // The year asked for, not the year saved in the book settings.
        var map = book is null ? null : taxMaps.Find(book.Chart, query.TaxYear);
        var title = book?.Chart == "sole-proprietor" ? "Schedule C mapping by account" : "Tax-line mapping by account";

        // One row per account with activity: the category, the line it feeds, what was recorded and
        // the deductible share. Meals are recorded at 100%; the deductible share is half (IRS Pub 463).
        var rows = new List<IReadOnlyList<string>>();
        var lineTotals = new Dictionary<string, (decimal Recorded, decimal Deductible)>();
        decimal totalIncome = 0m, totalExpenses = 0m, unmappedIncome = 0m, unmappedExpenses = 0m;
        foreach (var account in accounts.Where(a =>
                     a.Type is AccountType.Revenue or AccountType.Expense && balances.ContainsKey(a.Id))
                 .OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            var lineId = account.TaxLineId ?? (map is not null && map.AccountLines.TryGetValue(account.Code, out var mapped) ? mapped : null);
            var recorded = DisplayBalance(account.Type, balances[account.Id]);
            var meals = account is { Type: AccountType.Expense, IsMeals: true };
            var deductible = meals ? Math.Round(recorded * MealsDeductibleShare, 2, MidpointRounding.AwayFromZero) : recorded;
            if (lineId is null)
            {
                // Named apart from the line totals, so the totals never pass for the profit and loss.
                if (account.Type == AccountType.Revenue) unmappedIncome += recorded; else unmappedExpenses += recorded;
                rows.Add(Row(account.Code, masker.Mask(account.Name), string.Empty, "Not on a tax line", Fmt(recorded), string.Empty));
                continue;
            }
            if (account.Type == AccountType.Revenue) totalIncome += deductible; else totalExpenses += deductible;
            var previous = lineTotals.GetValueOrDefault(lineId);
            lineTotals[lineId] = (previous.Recorded + recorded, previous.Deductible + deductible);
            var label = map is not null && map.LineLabels.TryGetValue(lineId, out var lineLabel) ? masker.Mask(lineLabel) : string.Empty;
            rows.Add(Row(account.Code, masker.Mask(account.Name), lineId, label, Fmt(recorded), Fmt(deductible)));
        }

        foreach (var line in lineTotals.OrderBy(l => l.Key, StringComparer.Ordinal))
        {
            var label = map is not null && map.LineLabels.TryGetValue(line.Key, out var lineLabel) ? masker.Mask(lineLabel) : line.Key;
            rows.Add(Row(string.Empty, $"Line total: {label}", line.Key, string.Empty, Fmt(line.Value.Recorded), Fmt(line.Value.Deductible)));
        }
        if (unmappedIncome != 0m)
            rows.Add(Row(string.Empty, "Income not on a tax line", string.Empty, string.Empty, Fmt(unmappedIncome), string.Empty));
        if (unmappedExpenses != 0m)
            rows.Add(Row(string.Empty, "Expenses not on a tax line", string.Empty, string.Empty, Fmt(unmappedExpenses), string.Empty));
        rows.Add(Row(string.Empty, "Total income (deductible share)", string.Empty, string.Empty, string.Empty, Fmt(totalIncome)));
        rows.Add(Row(string.Empty, "Total expenses (deductible share)", string.Empty, string.Empty, string.Empty, Fmt(totalExpenses)));
        rows.Add(Row(string.Empty,
            "Meals are recorded at 100%; the deductible column shows the 50% share (IRS Pub 463, Schedule C line 24b); preparer to confirm.",
            string.Empty, string.Empty, string.Empty, string.Empty));
        return new ReportData("schedule-c-map", title, PeriodLabel(query),
            Cols("Account", "Account name", "Tax line", "Line label", "Recorded", "Deductible"), rows);
    }

    private async Task<ReportData> ReceiptsIndexAsync(ReportQuery query, CancellationToken ct)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var batch in (await imports.GetBatchesAsync(ct)).OrderBy(b => b.CreatedAtUtc))
        {
            var imported = DateOnly.FromDateTime(batch.CreatedAtUtc);
            if (imported < query.Range.From || imported > query.Range.To)
                continue;
            var staged = await imports.GetRowsAsync(batch.Id, ct);
            rows.Add(Row(
                batch.DocumentId.ToString(),
                batch.Extension,
                batch.Status.ToString(),
                batch.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                staged.Count.ToString(CultureInfo.InvariantCulture),
                staged.Count(r => r.Status == StagedRowStatus.Posted).ToString(CultureInfo.InvariantCulture),
                string.Empty,
                string.Empty));
        }

        // Each expense that became a posted entry, with or without a receipt on file.
        foreach (var e in (await expenses.ListAsync(ct))
                     .Where(e => e.PostedEntryId is not null && e.Date >= query.Range.From && e.Date <= query.Range.To)
                     .OrderBy(e => e.Date))
        {
            rows.Add(Row(e.ReceiptPaperId?.ToString() ?? string.Empty, "expense", e.Status.ToString(),
                e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), string.Empty, string.Empty,
                e.PostedEntryId!.Value.ToString(), e.ReceiptKept ? "yes" : "no"));
        }
        return new ReportData("receipts-index", "Receipts and imported documents index", PeriodLabel(query),
            Cols("Document", "Type", "Batch status", "Imported at (UTC)", "Rows", "Posted rows", "Entry", "Receipt kept"), rows);
    }

    /// <summary>Mileage log by date, with business miles by vehicle and in total, plus total miles for the year (personal trips included). The log is a record; no deduction or rate is computed.</summary>
    private async Task<ReportData> MileageLogAsync(ReportQuery query, CancellationToken ct)
    {
        var from = query.Range.From;
        var to = query.Range.To;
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
                e.Miles.ToString("0.###", CultureInfo.InvariantCulture), masker.Mask(e.Vehicle),
                e.SourcePaperId?.ToString() ?? string.Empty));
        }
        foreach (var v in byVehicle.OrderByDescending(kv => kv.Value))
            rows.Add(Row(string.Empty, $"Total — {masker.Mask(v.Key)}", string.Empty, v.Value.ToString("0.###", CultureInfo.InvariantCulture), string.Empty, string.Empty));
        rows.Add(Row(string.Empty, "Total business miles", string.Empty, total.ToString("0.###", CultureInfo.InvariantCulture), string.Empty, string.Empty));
        var milesLabel = query.IsCalendarYear ? "Total miles for the year" : "Total miles in the range";
        rows.Add(Row(string.Empty, milesLabel, string.Empty, totalAll.ToString("0.###", CultureInfo.InvariantCulture), string.Empty, string.Empty));
        return new ReportData("mileage-log", "Mileage log", PeriodLabel(query),
            Cols("Date", "Destination", "Business purpose", "Miles", "Vehicle", "Source paper"), rows);
    }

    /// <summary>Expense list by category, with receipt kept yes or no. Free text is masked.</summary>
    private async Task<ReportData> ExpenseListAsync(ReportQuery query, IReadOnlyList<Account> accounts, CancellationToken ct)
    {
        var from = query.Range.From;
        var to = query.Range.To;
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
        return new ReportData("expense-list", "Expense list", PeriodLabel(query),
            Cols("Date", "Paid to", "Business purpose", "Amount", "Category", "Receipt kept", "Status", "Matched line"), rows);
    }

    /// <summary>The audit trail for the range, oldest first. Details are masked; the local user id is left out.
    /// A row that carries an entry also shows that entry's own date, and a row that carries a period names it.</summary>
    private async Task<ReportData> EventLogAsync(ReportQuery query, CancellationToken ct)
    {
        var from = query.Range.From;
        var to = query.Range.To;
        // Newest first from the store; reversing before the stable sort keeps same-minute rows in write order.
        var records = (await ledger.EventLogRowsAsync(ct)).Reverse();
        var rows = new List<IReadOnlyList<string>>();
        foreach (var r in records
                     .Where(r => DateOnly.FromDateTime(r.OccurredAtUtc) >= from && DateOnly.FromDateTime(r.OccurredAtUtc) <= to)
                     .OrderBy(r => r.OccurredAtUtc))
        {
            // The action time is when the row was written; the entry's own date is a separate fact.
            var entryDate = r.EntryDate is { } d
                ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : string.Empty;
            var period = r.PeriodName.Length == 0 ? string.Empty : masker.Mask(r.PeriodName);
            rows.Add(Row(r.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                entryDate, period, r.Action, masker.Mask(r.Details)));
        }
        return new ReportData("event-log", "Event log", PeriodLabel(query),
            Cols("Date", "Entry date", "Period", "Action", "Details"), rows);
    }

    /// <summary>The 1099 vendor summary for the range. Tax IDs are last four only; recordkeeping support only, not tax advice.</summary>
    private async Task<ReportData> Vendor1099SummaryAsync(ReportQuery query, CancellationToken ct)
    {
        var range = query.Range;
        var order = new List<Guid>();
        var source = new Dictionary<Guid, Vendor1099Row>();
        var paid = new Dictionary<Guid, decimal>();
        var card = new Dictionary<Guid, decimal>();
        var counted = new Dictionary<Guid, decimal>();
        decimal? limit = null;
        DateOnly? generated = null;
        for (var year = range.From.Year; year <= range.To.Year; year++)
        {
            var summary = await vendor1099.HandleAsync(year, ct);
            generated = summary.GeneratedOn ?? generated;
            if (summary.Limit is decimal yearLimit)
                limit = yearLimit;
            foreach (var vendor in summary.Vendors)
            {
                var picked = vendor.Payments.Where(p => p.Date >= range.From && p.Date <= range.To).ToList();
                if (picked.Count == 0)
                    continue;
                if (source.TryAdd(vendor.VendorId, vendor))
                    order.Add(vendor.VendorId);
                foreach (var payment in picked)
                {
                    if (payment.Reversed)
                        continue;
                    paid[vendor.VendorId] = paid.GetValueOrDefault(vendor.VendorId) + payment.Amount;
                    if (payment.PaidBy == PaidBy.Card)
                        card[vendor.VendorId] = card.GetValueOrDefault(vendor.VendorId) + payment.Amount;
                    else
                        counted[vendor.VendorId] = counted.GetValueOrDefault(vendor.VendorId) + payment.Amount;
                }
            }
        }

        var rows = new List<IReadOnlyList<string>>();
        foreach (var id in order)
        {
            var vendor = source[id];
            // A 1099 is filed for one calendar year against that year's limit, so any other range leaves the status blank.
            var status = query.IsCalendarYear
                ? Status1099(vendor.Issue1099, limit, counted.GetValueOrDefault(id), card.GetValueOrDefault(id)) ?? string.Empty
                : string.Empty;
            rows.Add(Row(vendor.Name, vendor.TaxId, Fmt(paid.GetValueOrDefault(id)), Fmt(card.GetValueOrDefault(id)), status));
        }

        var paidHeader = query.IsCalendarYear ? $"Paid in {query.TaxYear}" : "Paid";
        var label = generated is { } on ? $"{PeriodLabel(query)}, generated {on:yyyy-MM-dd}" : PeriodLabel(query);
        return new ReportData("vendor-1099-summary", "1099 vendor summary", label,
            Cols("Vendor", "Tax ID", paidHeader, "Paid by card", "1099"), rows);
    }

    private static string? Status1099(bool issue1099, decimal? limit, decimal counted, decimal card)
    {
        if (!issue1099)
            return "Not marked for 1099";
        if (limit is null)
            return null;
        if (counted >= limit)
            return "Needs a 1099";
        if (counted == 0m && card > 0m)
            return "Card only";
        return "Under the limit";
    }

    /// <summary>Meals are generally 50% deductible (IRS Publication 463; Schedule C line 24b).</summary>
    private const decimal MealsDeductibleShare = 0.5m;

    // Stable ids for lines whose account is not on the chart. Not a real account.
    private static readonly Guid UncategorizedAssetId = new("aaaaaaaa-0000-4000-8000-000000000001");
    private static readonly Guid UncategorizedIncomeId = new("aaaaaaaa-0000-4000-8000-000000000002");

    /// <summary>Credits to an account that is not on the chart. Debits are assets, not income.</summary>
    private static decimal UncategorizedIncome(IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines)
    {
        var known = new HashSet<Guid>(accounts.Select(a => a.Id));
        decimal income = 0m;
        foreach (var line in lines)
        {
            if (known.Contains(line.AccountId) || line.Amount >= 0m)
                continue;
            income += -line.Amount;
        }
        return income;
    }

    /// <summary>
    /// Opening and ending signed balances. Income from calendar years before the
    /// as-of date rolls into retained earnings (or the owner's equity account),
    /// so a Jan 1 balance sheet already includes last year's net income.
    /// </summary>
    private sealed record Carry(
        Dictionary<Guid, decimal> Opening,
        Dictionary<Guid, decimal> Ending,
        decimal NetIncomeOpening,
        decimal NetIncomeEnding,
        decimal PriorOpenSigned,
        decimal PriorEndSigned,
        Guid? RollAccountId);

    private static Carry CarryBalances(
        IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines, ReportRange range, string? chart)
    {
        var typeById = accounts.ToDictionary(a => a.Id, a => a.Type);
        var roll = RollTarget(accounts, chart);
        var openStart = new DateOnly(range.From.Year, 1, 1);
        var endStart = new DateOnly(range.To.Year, 1, 1);
        var opening = new Dictionary<Guid, decimal>();
        var ending = new Dictionary<Guid, decimal>();
        decimal priorOpen = 0m, priorEnd = 0m, niOpen = 0m, niEnd = 0m;

        foreach (var line in lines)
        {
            // A posted line whose account is gone is still money. A credit is
            // uncategorized income. A debit is an uncategorized asset.
            var accountId = line.AccountId;
            if (!typeById.TryGetValue(line.AccountId, out var type))
            {
                if (line.Amount < 0m)
                {
                    type = AccountType.Revenue;
                    accountId = UncategorizedIncomeId;
                }
                else if (line.Amount > 0m)
                {
                    type = AccountType.Asset;
                    accountId = UncategorizedAssetId;
                }
                else
                {
                    continue;
                }
            }

            var income = type is AccountType.Revenue or AccountType.Expense;
            if (income)
            {
                if (line.Date < openStart)
                    priorOpen += line.Amount;
                else if (line.Date < range.From)
                {
                    niOpen += line.Amount;
                    Add(opening, accountId, line.Amount);
                }

                if (line.Date < endStart)
                    priorEnd += line.Amount;
                else if (line.Date <= range.To)
                {
                    niEnd += line.Amount;
                    Add(ending, accountId, line.Amount);
                }
            }
            else
            {
                if (line.Date < range.From)
                    Add(opening, accountId, line.Amount);
                if (line.Date <= range.To)
                    Add(ending, accountId, line.Amount);
            }
        }

        if (roll is not null)
        {
            Add(opening, roll.Id, priorOpen);
            Add(ending, roll.Id, priorEnd);
            priorOpen = 0m;
            priorEnd = 0m;
        }

        return new Carry(opening, ending, -niOpen, -niEnd, priorOpen, priorEnd, roll?.Id);
    }

    /// <summary>
    /// Sole proprietor and household books roll into an equity account whose name
    /// says owner, when the chart has one. Every other chart uses retained earnings.
    /// </summary>
    private static Account? RollTarget(IReadOnlyList<Account> accounts, string? chart)
    {
        var equity = accounts.Where(a => a.Type == AccountType.Equity).OrderBy(a => a.Code, StringComparer.Ordinal);
        var ownerBooks = chart is not null &&
            (chart.Equals("sole-proprietor", StringComparison.OrdinalIgnoreCase) ||
             chart.Equals("household", StringComparison.OrdinalIgnoreCase));
        if (ownerBooks)
        {
            var owner = equity.FirstOrDefault(a => a.Name.Contains("owner", StringComparison.OrdinalIgnoreCase));
            if (owner is not null)
                return owner;
        }

        return equity.FirstOrDefault(a => a.Name.Contains("retained earnings", StringComparison.OrdinalIgnoreCase));
    }

    private static bool Live(Carry carry, Guid accountId) =>
        carry.Opening.ContainsKey(accountId) || carry.Ending.ContainsKey(accountId);

    private static decimal Signed(Dictionary<Guid, decimal> balances, Guid accountId) =>
        balances.TryGetValue(accountId, out var signed) ? signed : 0m;

    private static void Add(Dictionary<Guid, decimal> balances, Guid accountId, decimal amount)
    {
        if (amount == 0m)
            return;
        balances[accountId] = balances.TryGetValue(accountId, out var sum) ? sum + amount : amount;
    }

    private static Dictionary<Guid, decimal> SignedBalances(IReadOnlyList<LedgerLine> lines) =>
        lines.GroupBy(l => l.AccountId).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));

    /// <summary>Debit-positive balance for asset and expense accounts; credit-positive negated for the rest.</summary>
    private static decimal DisplayBalance(AccountType type, decimal signed) =>
        type is AccountType.Liability or AccountType.Equity or AccountType.Revenue ? -signed : signed;

    private static string PeriodLabel(ReportQuery query) =>
        query.IsCalendarYear
            ? $"Tax year {query.TaxYear} (recordkeeping support only; not tax or legal advice)"
            : $"{query.Range.From:yyyy-MM-dd} to {query.Range.To:yyyy-MM-dd} (recordkeeping support only; not tax or legal advice)";

    private static string Fmt(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static IReadOnlyList<string> Cols(params string[] columns) => columns;

    private static IReadOnlyList<string> Row(params string[] cells) => cells;
}
