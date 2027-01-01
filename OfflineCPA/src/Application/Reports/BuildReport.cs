using System.Globalization;
using Application.Charts;
using Application.Interfaces;
using Application.Ledger;
using Application.Mileage;
using Application.Papers;
using Application.Papers.Ports;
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
    Get1099Summary vendor1099,
    IPaperStore papers,
    CashFlowReport? cashFlow = null,
    ICostOfGoodsStore? costOfGoods = null,
    IClock? clock = null)
{
    /// <summary>The map's id for Schedule C line 4.</summary>
    public const string CostOfGoodsLine = "SCHC-COGS";

    public async Task<ReportResult> HandleAsync(ReportQuery query, CancellationToken ct = default)
    {
        var range = query.Range;
        var accounts = await ledger.GetAccountsAsync(ct);
        // One read through the end date. Activity reports use the range; the balance
        // sheet and trial balance also keep everything dated before the start.
        var throughEnd = await ledger.GetLedgerLinesAsync(DateOnly.MinValue, range.To, ct);
        var lines = throughEnd.Where(l => l.Date >= range.From).ToList();
        var book = await settings.GetAsync(ct);
        // The basis is a recordkeeping label only; it is stated on the report as recorded, and the preparer confirms line F.
        var basis = string.IsNullOrWhiteSpace(book?.AccountingBasis) ? "cash" : book.AccountingBasis;
        // BG-153/BG-175: on the cash basis, open payables or receivables mean unpaid bills and
        // customer balances are not in the numbers. Decision 9: the warning rides on every
        // report view and every export, not just the Schedule C map and the P&L; the Schedule C
        // readiness stays a draft while it applies.
        var cashUnpaid = string.Equals(basis, "cash", StringComparison.OrdinalIgnoreCase)
            && OpenPayableReceivableCount(accounts, throughEnd) > 0;
        var warnings = (await BuildWarningsAsync(accounts, lines, ct, cashUnpaid))
            .Concat(await InventoryWarningsAsync(query, book, accounts, throughEnd, ct)).ToList();
        var carry = CarryBalances(accounts, throughEnd, range, book?.Chart);
        var report = query.Kind switch
        {
            ReportKind.TrialBalance => TrialBalance(query, accounts, carry),
            ReportKind.ProfitAndLoss => ProfitAndLoss(query, accounts, lines),
            ReportKind.BalanceSheet => BalanceSheet(query, accounts, carry),
            ReportKind.GeneralLedger => GeneralLedger(query, accounts, lines, await EntryNumbersAsync(ct)),
            ReportKind.TaxLineSummary => await TaxLineSummaryAsync(query, accounts, lines, throughEnd, ct),
            ReportKind.ScheduleCMap => await ScheduleCMapAsync(query, accounts, lines, throughEnd, ct, cashUnpaid),
            ReportKind.ReceiptsIndex => await ReceiptsIndexAsync(query, ct),
            ReportKind.MileageLog => await MileageLogAsync(query, ct),
            ReportKind.ExpenseList => await ExpenseListAsync(query, accounts, ct),
            ReportKind.Vendor1099Summary => await Vendor1099SummaryAsync(query, ct),
            ReportKind.EventLog => await EventLogAsync(query, ct),
            ReportKind.CashFlow => await CashFlowAsync(query, ct),
            ReportKind.Reconciliation => await ReconciliationAsync(query, accounts, lines, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(query), $"Unknown report kind {query.Kind}.")
        };
        return new ReportResult(report with { PeriodLabel = $"{report.PeriodLabel}, {basis} basis" }, warnings, basis);
    }

    /// <summary>Only sole-proprietor books file Schedule C, so only they get its map in the CPA packet.</summary>
    public async Task<bool> FilesScheduleCAsync(CancellationToken ct = default) =>
        (await settings.GetAsync(ct))?.Chart == "sole-proprietor";

    /// <summary>The chart of accounts for the CPA packet, with the tax line each account feeds. Names are masked.</summary>
    public async Task<ReportData> ChartOfAccountsAsync(int taxYear, CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct);
        var map = book is null ? null : taxMaps.Find(book.Chart, taxYear);
        var basis = string.IsNullOrWhiteSpace(book?.AccountingBasis) ? "cash" : book.AccountingBasis;
        var rows = (await ledger.GetAccountsAsync(ct))
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => Row(a.Code, masker.Mask(a.Name), a.Type.ToString(),
                a.TaxLineId ?? (map is not null && map.AccountLines.TryGetValue(a.Code, out var line) ? line : string.Empty),
                a.IsActive ? "active" : "inactive"))
            .ToList();
        return new ReportData("chart-of-accounts", "Chart of accounts", $"Tax year {taxYear}, {basis} basis",
            Cols("Code", "Name", "Type", "Tax line", "Status"), rows);
    }

    /// <summary>
    /// Accounts that owe or are owed money — the seeded 2000 Accounts Payable and any
    /// receivables account, by their seeded kind only — with a non-zero balance through
    /// the end date. A payroll liability is not a bill to a vendor, so its kind never counts.
    /// </summary>
    private static int OpenPayableReceivableCount(IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> throughEnd)
    {
        var balances = SignedBalances(throughEnd);
        return accounts.Count(a =>
            a.Kind is AccountKind.Payable or AccountKind.Receivable
            && balances.TryGetValue(a.Id, out var b) && b != 0m);
    }

    private async Task<IReadOnlyList<string>> BuildWarningsAsync(
        IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines, CancellationToken ct, bool cashUnpaid = false)
    {
        var warnings = new List<string>();
        if (cashUnpaid)
        {
            warnings.Add("Cash basis: you have unpaid bills or money customers still owe recorded (Accounts Payable / Accounts Receivable). These numbers include them; on cash basis they count only when paid. Your preparer can adjust.");
        }
        var imbalance = lines.Sum(l => l.Amount);
        if (imbalance != 0m)
        {
            warnings.Add($"The trial balance does not balance; debits minus credits is {Fmt(imbalance)}.");
        }

        var batches = await imports.GetBatchesAsync(ct);
        var stagedRows = new List<StagedRow>();
        foreach (var batch in batches)
            stagedRows.AddRange(await imports.GetRowsAsync(batch.Id, ct));
        // F2: a duplicate row is the same money as an earlier row. Once that twin is posted the money is
        // in the ledger, so the row is not waiting and the warning would never clear.
        var booked = stagedRows.Where(r => r.Status == StagedRowStatus.Posted)
            .Select(r => (r.Date, r.Amount, r.MatchKey)).ToHashSet();
        var unposted = stagedRows.Count(r => r.Status == StagedRowStatus.Pending
            || (r.Status == StagedRowStatus.Duplicate && !booked.Contains((r.Date, r.Amount, r.MatchKey))));
        if (unposted > 0)
        {
            warnings.Add($"{unposted} staged statement row(s) have not been posted to the ledger.");
        }

        var balances = SignedBalances(lines);
        // BG-243: the note is data-driven. An asset or liability account counts as unreconciled
        // only while it carries a balance in the range and its newest reconciliation marker is
        // not a finish; once every balance-carrying account is reconciled the note says so
        // instead of promising a feature that has since shipped.
        var reconciled = await new Application.Reconciliation.ReconciliationSummary(ledger).ReconciledAccountsAsync(ct);
        var reconciledIds = reconciled.Select(r => r.AccountId).ToHashSet();
        var unreconciled = accounts.Count(a =>
            (a.Type is AccountType.Asset or AccountType.Liability)
            && balances.TryGetValue(a.Id, out var b) && b != 0m
            && !reconciledIds.Contains(a.Id));
        if (unreconciled > 0)
        {
            warnings.Add(unreconciled == 1
                ? "1 asset or liability account with a balance is not reconciled to a statement yet; the Reconcile screen finishes it."
                : $"{unreconciled} asset and liability accounts with a balance are not reconciled to statements yet; the Reconcile screen finishes them.");
        }
        else if (reconciled.Count > 0)
        {
            warnings.Add("Every asset and liability account with a balance is reconciled to its statement.");
        }

        return warnings;
    }

    /// <summary>What a preparer should know about inventory, on every whole-year view and in the CPA packet.</summary>
    private async Task<IReadOnlyList<string>> InventoryWarningsAsync(
        ReportQuery query, BookSettings? book, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> throughEnd,
        CancellationToken ct)
    {
        if (book is null || !IsWholeTaxYear(query)
            || InventoryBooks.Read(query.TaxYear, book.Chart, accounts, throughEnd) is not { } stock)
            return Array.Empty<string>();

        var warnings = new List<string>();
        var typed = costOfGoods is null ? null : await costOfGoods.GetAsync(query.TaxYear, ct);
        foreach (var (line, entered, held) in new[]
                 {
                     (35, typed?.OpeningInventory ?? 0m, stock.Opening), (41, typed?.ClosingInventory ?? 0m, stock.Closing),
                 })
        {
            if (entered != 0m && entered != held)
                warnings.Add($"Part III: you typed {Fmt(entered)} for line {line}, but account {stock.Accounts} shows {Fmt(held)}. The report uses the account; check which is right.");
        }

        var map = taxMaps.YearsFor(book.Chart).Contains(query.TaxYear) ? taxMaps.Find(book.Chart, query.TaxYear) : null;
        var costAccounts = accounts.Where(a => a.Code == "5000" || ResolvedLine(a, map) == CostOfGoodsLine)
            .Select(a => a.Id).ToHashSet();
        var costOfGoodsSold = (typed?.Labor ?? 0m) + (typed?.Materials ?? 0m) + (typed?.OtherCosts ?? 0m)
            + throughEnd.Where(l => l.Date >= query.Range.From && costAccounts.Contains(l.AccountId)).Sum(l => l.Amount);
        warnings.AddRange(stock.Warnings(costOfGoodsSold));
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
        return new ReportData("balance-sheet", "Balance sheet", $"As of {query.Range.To:yyyy-MM-dd}",
            Cols("Section", "Code", "Name", "Amount", "Opening"), rows);
    }

    private ReportData GeneralLedger(ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines,
        IReadOnlyDictionary<Guid, string> numbers)
    {
        return new ReportData("general-ledger", "General ledger detail", PeriodLabel(query),
            Cols("Date", "Posted at", "Entry", "Memo", "Account", "Account name", "Debit", "Credit", "Reference", "Status", "Reverses"),
            LedgerRows(accounts, lines, numbers));
    }

    /// <summary>
    /// BG-162: the journal number people read instead of a 36-character id. Numbered over the whole book
    /// in posting order, so a range or drill-down shows the same number and a reversal gets its own.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, string>> EntryNumbersAsync(CancellationToken ct)
        => (await ledger.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue, ct))
            .OrderBy(l => l.PostedAtUtc ?? DateTime.MinValue)
            .ThenBy(l => l.Date)
            .ThenBy(l => l.EntryId)
            .Select(l => l.EntryId)
            .Distinct()
            .Select((id, index) => (id, number: $"JE-{index + 1}"))
            .ToDictionary(e => e.id, e => e.number);

    /// <summary>One row per ledger line, the shape the general ledger report and the drill-down share. Free text is masked.</summary>
    private IReadOnlyList<IReadOnlyList<string>> LedgerRows(IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines,
        IReadOnlyDictionary<Guid, string> numbers)
    {
        var accountById = accounts.ToDictionary(a => a.Id);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var line in lines)
        {
            var account = accountById.GetValueOrDefault(line.AccountId);
            var reference = string.IsNullOrWhiteSpace(line.Reference) ? null : masker.MaskForDisplay(line.Reference);
            rows.Add(Row(
                line.Date.ToString("yyyy-MM-dd"),
                line.PostedAtUtc is { } posted ? PaperAddChecks.LocalTime(posted, clock?.Zone ?? TimeZoneInfo.Local).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "before tracking",
                numbers[line.EntryId],
                masker.MaskForDisplay(line.Memo),
                account?.Code ?? line.AccountId.ToString(),
                masker.Mask(account?.Name ?? string.Empty),
                Fmt(line.Amount > 0m ? line.Amount : 0m),
                Fmt(line.Amount < 0m ? -line.Amount : 0m),
                reference ?? string.Empty,
                line.Status == JournalEntryStatus.Reversed ? "Reversed" : "Posted",
                line.ReversesEntryId is { } original ? numbers[original] : string.Empty));
        }
        return rows;
    }

    private static bool IsWholeTaxYear(ReportQuery query) =>
        query.Range.From == new DateOnly(query.TaxYear, 1, 1) && query.Range.To == new DateOnly(query.TaxYear, 12, 31);

    private async Task<ReportData> TaxLineSummaryAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines,
        IReadOnlyList<LedgerLine> throughEnd, CancellationToken ct)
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
        // TD-084: the CPA packet carries this report and not the Schedule C map, so Part III is named here too.
        if (costOfGoods is not null && IsWholeTaxYear(query) && map?.LineOrder.Contains(CostOfGoodsLine) == true)
        {
            var typed = await costOfGoods.GetAsync(query.TaxYear, ct);
            var stock = InventoryBooks.Read(query.TaxYear, book!.Chart, accounts, throughEnd);
            var posted = byLine.GetValueOrDefault(CostOfGoodsLine).Deductible;
            var line42 = CostOfGoodsLines.From(posted, typed, stock).Line42;
            if (line42 != posted)
            {
                rows.Add(Row(CostOfGoodsLine,
                    $"Line 4 after Part III ({(stock is null ? "typed inventory and costs" : "typed costs")} added; not posted)", Fmt(line42)));
                rows.Add(Row(string.Empty, "Net income after Part III (tax lines only)", Fmt(totalIncome - totalExpenses - (line42 - posted))));
            }
        }
        return new ReportData("tax-lines", "Tax-line summary", PeriodLabel(query),
            Cols("Line", "Label", "Amount"), rows);
    }

    private async Task<ReportData> ScheduleCMapAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, IReadOnlyList<LedgerLine> lines,
        IReadOnlyList<LedgerLine> throughEnd, CancellationToken ct, bool cashUnpaid = false)
    {
        var balances = SignedBalances(lines);
        var book = await settings.GetAsync(ct);
        // The year asked for, not the year saved in the book settings.
        var map = book is null ? null : taxMaps.Find(book.Chart, query.TaxYear);
        var title = book?.Chart == "sole-proprietor" ? "Schedule C mapping by account" : "Tax-line mapping by account";
        if (book?.Chart == "sole-proprietor")
        {
            // SC1: sole-proprietor books get the Schedule C form layout; every other chart keeps PR 159.
            return await SolePropScheduleCMapAsync(query, accounts, balances, throughEnd, book, map, title, ct, cashUnpaid);
        }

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
        var mealsSource = book?.Chart == "s-corporation" ? "IRS Pub 463, Form 1120-S line 20" : "IRS Pub 463";
        rows.Add(Row(string.Empty,
            $"Meals are recorded at 100%; the deductible column shows the 50% share ({mealsSource}); preparer to confirm.",
            string.Empty, string.Empty, string.Empty, string.Empty));
        return new ReportData("schedule-c-map", title, PeriodLabel(query),
            Cols("Account", "Account name", "Tax line", "Line label", "Recorded", "Deductible"), rows);
    }

    /// <summary>
    /// The Schedule C form layout for sole-proprietor books (SC1, SC1b council fixes): header and
    /// a draft-or-ready headline, readiness, the accounts still to map, balance-sheet accounts
    /// excluded on purpose as one summed row per category, Parts I, II and V in the map's line
    /// order with one subtotal per line with activity, the computed lines 3, 5, 7, 28 and 29,
    /// preparer note rows under their lines, a payroll warning, and a tie-out back to the books
    /// that opens with one plain sentence. Meals stay recorded at 100% with the 50% deductible
    /// share (IRS Pub 463). All free text is masked.
    /// </summary>
    /// <summary>The seeded account whose costs go on line 9 on top of the mileage rate.</summary>
    private const string ParkingAndTollsCode = "5210";

    /// <summary>Code and name: a book may already hold the owner's own 5210 for some other car cost.</summary>
    public static bool IsParkingAndTolls(Account account) =>
        account.Code == ParkingAndTollsCode && account.Name.Contains("Parking", StringComparison.OrdinalIgnoreCase);

    private async Task<ReportData> SolePropScheduleCMapAsync(
        ReportQuery query, IReadOnlyList<Account> accounts, Dictionary<Guid, decimal> balances,
        IReadOnlyList<LedgerLine> throughEnd, BookSettings book, TaxMap? map, string title, CancellationToken ct, bool cashUnpaid = false)
    {
        IReadOnlyList<string> order = map?.LineOrder ?? Array.Empty<string>();
        string Label(string lineId) =>
            map is not null && map.LineLabels.TryGetValue(lineId, out var l) ? masker.Mask(l) : string.Empty;

        // Income and expense accounts with activity in the range, in account-code order.
        var active = accounts.Where(a =>
                a.Type is AccountType.Revenue or AccountType.Expense && balances.ContainsKey(a.Id))
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .ToList();
        var resolved = active.ToDictionary(a => a.Id, a => ResolvedLine(a, map));
        decimal Recorded(Account a) => DisplayBalance(a.Type, balances[a.Id]);
        bool IsMeals(Account a) => a.Type == AccountType.Expense && a.IsMeals;

        // TD-083: with business miles in the log, line 9 takes the standard rate (report-only, never
        // posted). Parking and tolls are added on top; other car costs are listed but not added.
        var trips = (await mileage.ListAsync(ct))
            .Where(t => t.Date >= query.Range.From && t.Date <= query.Range.To && !t.IsPersonal && !t.IsCommuting);
        var mileageAmount = GetMileageLog
            .RateWindows(taxMaps.MileageRates(query.TaxYear), trips.Select(t => (t.Date, t.Miles)))
            .Sum(w => w.Amount);
        bool LeftOffLine9(Account a) =>
            mileageAmount > 0m && resolved[a.Id] == "SCHC-9" && !IsParkingAndTolls(a);
        decimal Deductible(Account a) => IsMeals(a)
            ? Math.Round(Recorded(a) * MealsDeductibleShare, 2, MidpointRounding.AwayFromZero)
            : LeftOffLine9(a) ? 0m : Recorded(a);

        var rows = new List<IReadOnlyList<string>>();

        // Header: whose books these are, the year, the basis label and the lock status.
        var yearLocked = (await ledger.FindLockedThroughAsync(ct)) >= new DateOnly(query.TaxYear, 12, 31);
        rows.Add(Row(string.Empty, "Business name", string.Empty, masker.Mask(book.BusinessName), string.Empty, string.Empty, "Header"));
        rows.Add(Row(string.Empty, "Tax year", string.Empty, query.TaxYear.ToString(CultureInfo.InvariantCulture), string.Empty, string.Empty, "Header"));
        // SC1b council decision: the basis row names what the preparer confirms; the value stays the book's own basis.
        rows.Add(Row(string.Empty, "Basis as recorded; your preparer confirms line F.", string.Empty, book.AccountingBasis, string.Empty, string.Empty, "Header"));
        rows.Add(Row(string.Empty, "Lock status", string.Empty,
            yearLocked ? "The year is locked" : "Numbers can still change until you lock the year",
            string.Empty, string.Empty, "Header"));

        // The headline row is inserted at this position once line 29 is known (below).
        var headlineAt = rows.Count;

        // Status: one readiness row. BG-154: ready needs the year locked, every income and
        // expense account mapped, and no unimported papers in the inbox. SCHC-NONE counts as
        // resolved on purpose; balance-sheet accounts are never unmapped, so they never block
        // readiness. BG-153: on the cash basis an open payable or receivable keeps the report
        // a draft even when everything else is ready.
        var unmapped = active.Where(a => resolved[a.Id] is null).ToList();
        var unimportedPapers = (await papers.ListAsync(ct)).Count(InboxRule.IsUnimported);
        var ready = yearLocked && unmapped.Count == 0 && unimportedPapers == 0 && !cashUnpaid;
        var statusText = ready ? "Ready for your CPA"
            : !yearLocked || unmapped.Count > 0 || unimportedPapers > 0 ? "Not ready for your CPA"
            : "Draft";
        rows.Add(Row(string.Empty, statusText, string.Empty, string.Empty, string.Empty, string.Empty, "Status"));
        if (unimportedPapers > 0)
        {
            rows.Add(Row(string.Empty,
                $"{unimportedPapers} paper(s) in your inbox are not imported yet; add each one or leave it out on purpose.",
                string.Empty, string.Empty, string.Empty, string.Empty, "Warning"));
        }

        // To do: one row per unmapped income or expense account with activity, named apart from the totals.
        decimal unmappedIncome = 0m, unmappedExpenses = 0m;
        foreach (var account in unmapped)
        {
            if (account.Type == AccountType.Revenue) unmappedIncome += Recorded(account); else unmappedExpenses += Recorded(account);
            rows.Add(Row(account.Code, masker.Mask(account.Name), string.Empty,
                $"See what's in {masker.Mask(account.Name)}, then pick a line",
                Fmt(Recorded(account)), string.Empty, "To do"));
        }

        // Excluded on purpose: one summed row per balance-sheet kind, in a fixed order. A row shows
        // "none found" only when none of its accounts moved; otherwise the absolute value of its net
        // signed movement, even when that nets to 0.00. The kind is set by the seeded chart; null
        // reads as NotSure. Only Asset/Liability/Equity accounts are considered.
        var excluded = accounts.Where(a =>
                a.Type is AccountType.Asset or AccountType.Liability or AccountType.Equity
                && balances.TryGetValue(a.Id, out var signed) && signed != 0m)
            .ToList();
        AccountKind KindOf(Account a) => a.Kind ?? AccountKind.NotSure;
        void ExcludedRow(string label, IEnumerable<Account> bucket)
        {
            var moved = bucket.ToList();
            rows.Add(Row(string.Empty, string.Empty, string.Empty, label,
                moved.Count == 0 ? "none found" : Fmt(Math.Abs(moved.Sum(a => balances[a.Id]))),
                string.Empty, "Excluded on purpose"));
        }
        ExcludedRow("Money in your bank accounts - not income or expense", excluded.Where(a => KindOf(a) == AccountKind.Bank));
        ExcludedRow("Money customers owe you - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.Receivable));
        ExcludedRow("Inventory movement - counted in cost of goods sold, Part III", excluded.Where(a => KindOf(a) == AccountKind.Inventory));
        // Fixed assets split by movement side: a purchase is a debit, a disposal is a credit.
        ExcludedRow("Equipment and other asset purchases - goes to depreciation, preparer to handle",
            excluded.Where(a => KindOf(a) == AccountKind.FixedAsset && balances[a.Id] > 0m));
        ExcludedRow("Fixed assets sold or retired - preparer to handle",
            excluded.Where(a => KindOf(a) == AccountKind.FixedAsset && balances[a.Id] < 0m));
        ExcludedRow("Accumulated depreciation - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.AccumulatedDepreciation));
        ExcludedRow("Credit card balances - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.CreditCard));
        ExcludedRow("Bills you owe - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.Payable));
        ExcludedRow("Payroll liabilities - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.PayrollLiability));
        ExcludedRow("Sales tax imposed on the buyer and collected - not income or expense", excluded.Where(a => KindOf(a) == AccountKind.SalesTaxPayable));
        // Credit-side growth on a loan is money received; debit-side is principal repaid.
        ExcludedRow("Loan money received", excluded.Where(a => KindOf(a) == AccountKind.Loan && balances[a.Id] < 0m));
        ExcludedRow("Loan principal", excluded.Where(a => KindOf(a) == AccountKind.Loan && balances[a.Id] > 0m));
        ExcludedRow("Money you took out - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.OwnerDraws));
        ExcludedRow("Money you put in - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.OwnerContributions));
        ExcludedRow("Starting balances you entered - not income", excluded.Where(a => KindOf(a) == AccountKind.StartingBalances));
        ExcludedRow("Not sure what this is - not on Schedule C", excluded.Where(a => KindOf(a) == AccountKind.NotSure));
        rows.Add(Row(string.Empty, "Transfers between your own accounts are not income or expense.",
            string.Empty, string.Empty, string.Empty, string.Empty, "Excluded on purpose"));

        // Part I: lines 1, 2, 4 (COGS) and 6 in the map order, account rows then one subtotal per
        // line with activity, with the computed lines 3, 5 and 7 interleaved in form order.
        // SCHC-2 is contra-revenue: the form subtracts line 2, so it shows positive.
        var partOne = new[] { "SCHC-1", "SCHC-2", "SCHC-COGS", "SCHC-6" };
        var partOneInOrder = order.Where(id => partOne.Contains(id)).ToList();

        // The computed Part I lines, on the deductible (form) amounts. Labels are word-for-word
        // from the form and its instructions (irs.gov/pub/irs-pdf/f1040sc.pdf, irs.gov/instructions/i1040sc).
        decimal FormLine(string lineId)
        {
            var raw = active.Where(a => resolved[a.Id] == lineId).Sum(Deductible);
            return lineId == "SCHC-2" ? -raw : raw;
        }
        var line3 = FormLine("SCHC-1") - FormLine("SCHC-2");
        // TD-084: Part III is a whole-year figure, so a month or quarter report leaves it out.
        var saved = costOfGoods is null ? null : await costOfGoods.GetAsync(query.TaxYear, ct);
        var inventory = InventoryBooks.Read(query.TaxYear, book.Chart, accounts, throughEnd);
        var wholeYear = IsWholeTaxYear(query) && partOneInOrder.Contains(CostOfGoodsLine);
        var stock = wholeYear ? inventory : null;
        var postedCosts = FormLine(CostOfGoodsLine);
        var partThree = wholeYear && (saved is not null || stock is not null)
            ? CostOfGoodsLines.From(postedCosts, saved, stock)
            : null;
        var line4 = partThree?.Line42 ?? postedCosts;
        var inventoryChange = line4 - postedCosts;
        var line5 = line3 - line4;
        var line7 = line5 + FormLine("SCHC-6");
        void ComputedRow(string lineId, string label, decimal amount) =>
            rows.Add(Row(string.Empty, string.Empty, lineId, label, Fmt(amount), Fmt(amount), "Part I"));

        foreach (var lineId in partOneInOrder)
        {
            var onLine = active.Where(a => resolved[a.Id] == lineId).ToList();
            var sign = lineId == "SCHC-2" ? -1m : 1m;
            foreach (var account in onLine)
            {
                rows.Add(Row(account.Code, masker.Mask(account.Name), lineId, Label(lineId),
                    Fmt(sign * Recorded(account)), Fmt(sign * Deductible(account)), "Part I"));
            }
            if (onLine.Count > 0 || (lineId == CostOfGoodsLine && (inventoryChange != 0m || stock is not null)))
            {
                var sum = (Recorded: sign * onLine.Sum(Recorded), Deductible: lineId == CostOfGoodsLine ? line4 : sign * onLine.Sum(Deductible));
                rows.Add(Row(string.Empty, "Subtotal", lineId, Label(lineId), Fmt(sum.Recorded), Fmt(sum.Deductible), "Part I"));
                // Note rows sit directly under their line's subtotal (SC1b council decision).
                if (lineId == "SCHC-1")
                {
                    rows.Add(Row(string.Empty, "Compare with the 1099-NEC and 1099-K forms you received.",
                        string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                }
                if (lineId == "SCHC-COGS")
                {
                    rows.Add(Row(string.Empty, partThree is { } p
                            ? $"Line 4 equals line 42 in Part III: {Fmt(p.Line35)} at start of year + {Fmt(p.Line36)} purchases + {Fmt(p.Line37)} labor + {Fmt(p.Line38)} materials + {Fmt(p.Line39)} other - {Fmt(p.Line41)} at end of year = {Fmt(line4)}."
                                + (stock is null ? string.Empty : $" Lines 35 and 41 come from account {stock.Accounts}.")
                            : saved is not null || inventory is not null ? "Part III covers the whole tax year, so this shorter report shows posted purchases only."
                            : "Line 4 equals line 42. If you keep inventory, fill in Part III below; until then this is what you posted.",
                        string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                }
            }
            else
            {
                // The form lists every line; a line without activity shows dimmed with no subtotal.
                rows.Add(Row(string.Empty, string.Empty, lineId, Label(lineId), string.Empty, string.Empty, "Part I"));
            }
            // Computed lines anchored in form order after their inputs.
            if (lineId == "SCHC-2") ComputedRow("SCHC-3", "Line 3: Subtract line 2 from line 1", line3);
            if (lineId == "SCHC-COGS") ComputedRow("SCHC-5", "Line 5: Gross profit. Subtract line 4 from line 3", line5);
            if (lineId == "SCHC-6") ComputedRow("SCHC-7", "Line 7: Gross income. Add lines 5 and 6", line7);
        }
        // A map missing an anchor line still gets its computed rows, after the Part I lines.
        if (!partOneInOrder.Contains("SCHC-2")) ComputedRow("SCHC-3", "Line 3: Subtract line 2 from line 1", line3);
        if (!partOneInOrder.Contains("SCHC-COGS")) ComputedRow("SCHC-5", "Line 5: Gross profit. Subtract line 4 from line 3", line5);
        if (!partOneInOrder.Contains("SCHC-6")) ComputedRow("SCHC-7", "Line 7: Gross income. Add lines 5 and 6", line7);

        // The 27b accounts are itemized in Part V; the Part II subtotal carries their total.
        var partV = active.Where(a => resolved[a.Id] == "SCHC-27B").ToList();
        var partVRecorded = partV.Sum(Recorded);
        var partVDeductible = partV.Sum(Deductible);

        // Part II: every remaining line in the map order, account rows then one subtotal per line.
        decimal line28 = 0m;
        // Per-line deductible totals, for the payroll check below.
        decimal LineDeductible(string lineId) => active.Where(a => resolved[a.Id] == lineId).Sum(Deductible);
        foreach (var lineId in order.Where(id => id != "SCHC-NONE" && !partOne.Contains(id)))
        {
            if (lineId == "SCHC-27B")
            {
                if (partV.Count > 0)
                {
                    line28 += partVDeductible;
                    rows.Add(Row(string.Empty, "Subtotal", lineId, Label(lineId), Fmt(partVRecorded), Fmt(partVDeductible), "Part II"));
                }
                else
                {
                    rows.Add(Row(string.Empty, string.Empty, lineId, Label(lineId), string.Empty, string.Empty, "Part II"));
                }
                continue;
            }
            var onLine = active.Where(a => resolved[a.Id] == lineId).ToList();
            foreach (var account in onLine)
            {
                rows.Add(Row(account.Code, masker.Mask(account.Name), lineId, Label(lineId),
                    Fmt(Recorded(account)), Fmt(Deductible(account)), "Part II"));
            }
            var fromLog = lineId == "SCHC-9" ? mileageAmount : 0m;
            if (fromLog > 0m)
            {
                rows.Add(Row(string.Empty, "Mileage at the standard rate (from the trip log)", lineId, Label(lineId),
                    string.Empty, Fmt(fromLog), "Part II"));
            }
            if (onLine.Count > 0 || fromLog > 0m)
            {
                var sum = (Recorded: onLine.Sum(Recorded), Deductible: onLine.Sum(Deductible) + fromLog);
                line28 += sum.Deductible;
                rows.Add(Row(string.Empty, "Subtotal", lineId, Label(lineId), Fmt(sum.Recorded), Fmt(sum.Deductible), "Part II"));
                // Note rows sit directly under their line's subtotal (SC1b council decision).
                switch (lineId)
                {
                    case "SCHC-9":
                        if (fromLog > 0m)
                        {
                            rows.Add(Row(string.Empty, "Standard mileage rate used: parking and tolls are added; fuel, repairs and other car costs are listed for your CPA, not added.",
                                string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                        }
                        rows.Add(Row(string.Empty, "Needs Part IV or Form 4562; your preparer completes it.",
                            string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                        break;
                    case "SCHC-13":
                        // Mockup rev 3 note, OK'd by the owner: book and tax depreciation are different figures.
                        rows.Add(Row(string.Empty, "Book depreciation from your books; your preparer figures tax depreciation on Form 4562.",
                            string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                        break;
                    case "SCHC-24B":
                        // The math stays at the 50% share (IRS Pub 463); the 80% DOT rate is named for the preparer.
                        rows.Add(Row(string.Empty, "Usually 50%; 80% for DOT hours-of-service workers; preparer confirms.",
                            string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                        break;
                    case "SCHC-26":
                        rows.Add(Row(string.Empty, "Don't include pay to yourself.",
                            string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                        // Payroll check (BG-125): employer payroll taxes belong on line 23, so wages
                        // with no line 23 activity at all get a warning right under the note.
                        if (sum.Deductible > 0m && LineDeductible("SCHC-23") == 0m)
                        {
                            rows.Add(Row(string.Empty, "Employer payroll taxes usually go on line 23; check with your CPA.",
                                string.Empty, string.Empty, string.Empty, string.Empty, "Warning"));
                        }
                        break;
                    case "SCHC-27A":
                        rows.Add(Row(string.Empty, "Needs Form 7205.",
                            string.Empty, string.Empty, string.Empty, string.Empty, "Note"));
                        break;
                }
            }
            else
            {
                // The form lists every line; a line without activity shows dimmed with no subtotal.
                rows.Add(Row(string.Empty, string.Empty, lineId, Label(lineId), string.Empty, string.Empty, "Part II"));
            }
        }

        // Computed lines 28 and 29, then the note about the lines the preparer completes. Labels are
        // word-for-word from the form (irs.gov/pub/irs-pdf/f1040sc.pdf). While any account is
        // unmapped the figures are draft, so the line labels say so (SC1b council decision).
        var line29 = line7 - line28;
        var notFinal = unmapped.Count > 0 ? " (not final)" : string.Empty;
        rows.Add(Row(string.Empty, string.Empty, "SCHC-28",
            "Line 28: Total expenses before expenses for business use of home. Add lines 8 through 27b" + notFinal,
            Fmt(line28), Fmt(line28), "Part II"));
        rows.Add(Row(string.Empty, string.Empty, "SCHC-29",
            "Line 29: Tentative profit or (loss). Subtract line 28 from line 7" + notFinal,
            Fmt(line29), Fmt(line29), "Part II"));
        rows.Add(Row(string.Empty, "Line 30 (home office) and line 31 are completed on the return by your preparer.",
            string.Empty, string.Empty, string.Empty, string.Empty, "Note"));

        // Headline, inserted up under the header rows: draft while any account is unmapped,
        // plain line 29 once every account is mapped (SC1b council decision). The draft amount
        // uses the same add-back sign convention as the tie-out sentence below: unmapped
        // expenses minus unmapped income.
        var headline = unmapped.Count > 0
            ? $"Draft line 29, before {unmapped.Count} unmapped account(s) (${Fmt(unmappedExpenses - unmappedIncome)})"
            : $"Line 29: ${Fmt(line29)}";
        rows.Insert(headlineAt, Row(string.Empty, string.Empty, string.Empty, headline, string.Empty, string.Empty, "Headline"));

        // Part V: one row per 27b account with activity, then the total that feeds line 27b.
        // It sits after the computed lines, the same order the approved mockup shows.
        if (partV.Count > 0)
        {
            foreach (var account in partV)
            {
                rows.Add(Row(account.Code, masker.Mask(account.Name), "SCHC-27B", Label("SCHC-27B"),
                    Fmt(Recorded(account)), Fmt(Deductible(account)), "Part V"));
            }
            rows.Add(Row(string.Empty, "Part V total (line 48) - feeds line 27b", "SCHC-27B", string.Empty,
                Fmt(partVRecorded), Fmt(partVDeductible), "Part V"));
        }

        // Tie-out: the books' own net income walked to line 29, so a difference names its cause.
        var bookNet = active.Where(a => a.Type == AccountType.Revenue).Sum(Recorded)
            - active.Where(a => a.Type == AccountType.Expense).Sum(Recorded);
        var mealsAddBack = active.Where(IsMeals).Sum(a => Recorded(a) - Deductible(a));
        var unmappedAddBack = unmappedExpenses - unmappedIncome;
        // Income and expense accounts the map parks on SCHC-NONE: on the books, not on the form.
        var noneAccounts = active.Where(a => resolved[a.Id] == "SCHC-NONE").ToList();
        var noneIncome = noneAccounts.Where(a => a.Type == AccountType.Revenue).Sum(Recorded);
        var noneExpenses = noneAccounts.Where(a => a.Type == AccountType.Expense).Sum(Recorded);
        var noneAddBack = noneExpenses - noneIncome;
        var carLeftOff = active.Where(LeftOffLine9).Sum(Recorded);
        var tieOut = bookNet + mealsAddBack + unmappedAddBack + noneAddBack + carLeftOff - mileageAmount - inventoryChange;

        // First row: one plain sentence built from the real numbers (SC1b council decision). A
        // clause drops out entirely when its amount is zero; a negative book net reads as a loss.
        // BG-195: the sentence names every adjustment the tie-out table shows — meals, unmapped
        // accounts, and the not-on-Schedule-C take-out — each built from the same numbers.
        string Signed(decimal amount) => (amount < 0m ? "-" : "+") + "$" + Fmt(Math.Abs(amount));
        var clauses = new List<string>();
        if (mealsAddBack != 0m)
        {
            clauses.Add($"half of meals don't count ({Signed(mealsAddBack)})");
        }
        if (unmappedAddBack != 0m)
        {
            clauses.Add($"{unmapped.Count} account(s) aren't on a line yet ({Signed(unmappedAddBack)})");
        }
        if (noneAddBack != 0m)
        {
            clauses.Add($"items not on Schedule C come out ({Signed(noneAddBack)})");
        }
        if (mileageAmount != 0m)
        {
            clauses.Add($"the mileage rate replaces car costs ({Signed(carLeftOff - mileageAmount)})");
        }
        if (inventoryChange != 0m)
        {
            clauses.Add($"Part III changes cost of goods sold ({Signed(-inventoryChange)})");
        }
        var because = clauses.Count == 0 ? string.Empty : " because " + string.Join(" and ", clauses);
        rows.Add(Row(string.Empty, string.Empty, string.Empty,
            $"Your books show ${Fmt(Math.Abs(bookNet))} {(bookNet < 0m ? "loss" : "profit")}; the form shows ${Fmt(line29)}{because}.",
            string.Empty, string.Empty, "Tie-out"));

        void TieOutRow(string step, decimal amount) =>
            rows.Add(Row(string.Empty, string.Empty, string.Empty, step, Fmt(amount), string.Empty, "Tie-out"));
        TieOutRow("Books P&L net income for the same period (all income and expense accounts, recorded at 100%)", bookNet);
        TieOutRow("Add back the non-deductible share of meals (usually 50%; 80% for DOT hours-of-service workers; preparer confirms)", mealsAddBack);
        TieOutRow("Add back items not on a Schedule C line yet (unmapped accounts)", unmappedAddBack);
        TieOutRow("Take out items not on Schedule C (not deductible)", noneAddBack);
        if (mileageAmount != 0m)
        {
            TieOutRow("Add back car costs left off line 9 (standard mileage rate used)", carLeftOff);
            TieOutRow("Take out mileage at the standard rate (from the trip log, not posted)", -mileageAmount);
        }
        if (inventoryChange != 0m)
        {
            TieOutRow("Take out inventory change and typed costs from Part III (not posted)", -inventoryChange);
        }
        foreach (var account in noneAccounts)
        {
            rows.Add(Row(account.Code, masker.Mask(account.Name), "SCHC-NONE", string.Empty,
                Fmt(Recorded(account)), string.Empty, "Tie-out"));
        }
        TieOutRow("Line 29 per this tie-out", tieOut);
        TieOutRow("Line 29 on the report above (form path)", line29);
        var difference = line29 - tieOut;
        TieOutRow("Difference", difference);
        if (difference != 0m)
        {
            // Accounts resolved to a line outside the form order are what the form path dropped.
            // SCHC-NONE accounts are already walked explicitly by the take-out step above.
            var formOrder = order.Where(id => id != "SCHC-NONE").ToHashSet();
            foreach (var account in active.Where(a => resolved[a.Id] is { } id && id != "SCHC-NONE" && !formOrder.Contains(id)))
            {
                rows.Add(Row(account.Code, masker.Mask(account.Name), resolved[account.Id]!, string.Empty,
                    Fmt(Recorded(account)), string.Empty, "Tie-out"));
            }
        }

        // The meals footnote, kept from the PR 159 layout; SC1b adds the 80% DOT rate next to the
        // unchanged 50% math and the IRS Pub 463 citation.
        rows.Add(Row(string.Empty,
            "Meals are recorded at 100%; the deductible column shows the 50% share (IRS Pub 463, Schedule C line 24b); 80% for DOT hours-of-service workers; preparer to confirm.",
            string.Empty, string.Empty, string.Empty, string.Empty, "Note"));

        // Records footer (SC1b council decision). Section "Final Note" so the screen renders it
        // as the footer above the action bar, not as a worksheet note.
        rows.Add(Row(string.Empty,
            "Keep receipts, invoices, deposit slips and canceled checks, generally for 3 years (IRS Pub 583). Keep employment tax records for at least 4 years after filing the 4th quarter for the year (IRS employment tax recordkeeping).",
            string.Empty, string.Empty, string.Empty, string.Empty, "Final Note"));

        return new ReportData("schedule-c-map", title, PeriodLabel(query),
            Cols("Account", "Account name", "Tax line", "Line label", "Recorded", "Deductible", "Section"), rows);
    }

    /// <summary>The account's own line wins; otherwise the map's line for its code. Null means unmapped.</summary>
    private static string? ResolvedLine(Account account, TaxMap? map) =>
        account.TaxLineId ?? (map is not null && map.AccountLines.TryGetValue(account.Code, out var mapped) ? mapped : null);

    /// <summary>
    /// The ledger lines behind one Schedule C map line or one account, for the drill-down route.
    /// Columns mirror the general ledger report and all free text is masked. Exactly one of
    /// line or account is required; an unknown line id or account code raises ArgumentException,
    /// which the endpoint answers as a masked 400. Read-only: it never posts.
    /// </summary>
    public async Task<ReportData> ScheduleCDrillDownAsync(
        ReportQuery query, string? line, string? account, CancellationToken ct = default)
    {
        if ((line is null) == (account is null))
        {
            throw new ArgumentException("Pass exactly one of line or account.");
        }

        var book = await settings.GetAsync(ct);
        TaxMap? map = null;
        if (book is not null)
        {
            try
            {
                map = taxMaps.Find(book.Chart, query.TaxYear);
            }
            catch (InvalidOperationException)
            {
                // No map for the year: every line id is unknown, answered as a 400 below.
            }
        }

        var accounts = await ledger.GetAccountsAsync(ct);
        HashSet<Guid> accountIds;
        if (line is not null)
        {
            if (map is null || !map.LineIds.Contains(line))
            {
                throw new ArgumentException($"Unknown tax line '{line}'.");
            }
            accountIds = accounts.Where(a => ResolvedLine(a, map) == line).Select(a => a.Id).ToHashSet();
        }
        else
        {
            var found = accounts.FirstOrDefault(a => string.Equals(a.Code, account, StringComparison.Ordinal));
            if (found is null)
            {
                throw new ArgumentException($"Unknown account code '{account}'.");
            }
            accountIds = new HashSet<Guid> { found.Id };
        }

        var range = query.Range;
        var lines = (await ledger.GetLedgerLinesAsync(range.From, range.To, ct))
            .Where(l => accountIds.Contains(l.AccountId))
            .OrderBy(l => l.Date)
            .ThenBy(l => l.EntryId)
            .ThenBy(l => l.AccountId)
            .ToList();
        var title = line is not null ? $"Schedule C line {line} drill-down" : $"Account {account} drill-down";
        return new ReportData("schedule-c-map-drill-down", title, PeriodLabel(query),
            Cols("Date", "Posted at", "Entry", "Memo", "Account", "Account name", "Debit", "Credit", "Reference", "Status", "Reverses"),
            LedgerRows(accounts, lines, await EntryNumbersAsync(ct)));
    }

    private async Task<ReportData> ReceiptsIndexAsync(ReportQuery query, CancellationToken ct)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var batch in (await imports.GetBatchesAsync(ct)).OrderBy(b => b.CreatedAtUtc))
        {
            var importedAt = PaperAddChecks.LocalTime(batch.CreatedAtUtc, clock?.Zone ?? TimeZoneInfo.Local);
            var imported = DateOnly.FromDateTime(importedAt);
            if (imported < query.Range.From || imported > query.Range.To)
                continue;
            var staged = await imports.GetRowsAsync(batch.Id, ct);
            rows.Add(Row(
                batch.DocumentId.ToString(),
                batch.Extension,
                batch.Status.ToString(),
                importedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                staged.Count.ToString(CultureInfo.InvariantCulture),
                staged.Count(r => r.Status == StagedRowStatus.Posted).ToString(CultureInfo.InvariantCulture),
                string.Empty,
                string.Empty));
        }

        // Each expense tied to an entry, with or without a receipt on file. TD-080: the index lists
        // every entry with a kept receipt linked, not only the entries an expense created. A kept
        // receipt reaches an entry through the entry the expense posted, the posted entry the expense
        // matched (a card line already in the books), or the staged row it matched once that row posts.
        foreach (var e in (await expenses.ListAsync(ct))
                     .Where(e => e.Date >= query.Range.From && e.Date <= query.Range.To)
                     .OrderBy(e => e.Date))
        {
            var entryId = e.PostedEntryId ?? e.MatchedEntryId ?? await PostedEntryForRowAsync(e.MatchedStagedRowId, ct);
            if (e.PostedEntryId is null && (entryId is null || !e.ReceiptKept))
                continue;
            rows.Add(Row(e.ReceiptPaperId?.ToString() ?? string.Empty, "expense", e.Status.ToString(),
                e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), string.Empty, string.Empty,
                entryId?.ToString() ?? string.Empty, e.ReceiptKept ? "yes" : "no"));
        }
        return new ReportData("receipts-index", "Receipts and imported documents index", PeriodLabel(query),
            Cols("Document", "Type", "Batch status", "Imported at (local time)", "Rows", "Posted rows", "Entry", "Receipt kept"), rows);
    }

    /// <summary>The entry a matched staged row became once it posted; null while the row still waits in Sort and post.</summary>
    private async Task<Guid?> PostedEntryForRowAsync(Guid? stagedRowId, CancellationToken ct)
    {
        if (stagedRowId is null)
            return null;
        var row = await imports.FindRowAsync(stagedRowId.Value, ct);
        return row is not null && row.Status == StagedRowStatus.Posted ? row.JournalEntryId : null;
    }

    /// <summary>Mileage log by date, with business miles by vehicle and in total, plus total miles for the year (personal trips included). The log report is the record; line 9 on the Schedule C map prices it.</summary>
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
            if (!e.IsBusiness)
            {
                rows.Add(Row(e.Date.ToString("yyyy-MM-dd"), masker.Mask(e.Destination), masker.Mask(e.Purpose),
                    e.IsPersonal ? "personal (not business miles)" : "commuting (not business miles)", masker.Mask(e.Vehicle), e.SourcePaperId?.ToString() ?? string.Empty));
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
        foreach (var (r, at) in records
                     .Select(r => (Row: r, At: PaperAddChecks.LocalTime(r.OccurredAtUtc, clock?.Zone ?? TimeZoneInfo.Local)))
                     .Where(x => DateOnly.FromDateTime(x.At) >= from && DateOnly.FromDateTime(x.At) <= to)
                     .OrderBy(x => x.Row.OccurredAtUtc))
        {
            // The action time is when the row was written; the entry's own date is a separate fact.
            var entryDate = r.EntryDate is { } d
                ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : string.Empty;
            var period = r.PeriodName.Length == 0 ? string.Empty : masker.Mask(r.PeriodName);
            rows.Add(Row(at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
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

    /// <summary>
    /// TD-082: the indirect-method cash-flow report as a ReportData, in the same
    /// Section/Code/Name/Amount shape as the profit and loss. One row per account that
    /// moved, in its own section, then one total row per section, the net change in cash
    /// the sections add up to, the actual movement of the cash accounts, and the tie-out
    /// difference. A tie-out failure rides as a visible row, never hidden. Account names
    /// arrive already masked from CashFlowReport; positive always means money came in.
    /// </summary>
    private async Task<ReportData> CashFlowAsync(ReportQuery query, CancellationToken ct)
    {
        // The host injects the use case; a directly constructed BuildReport (the tests)
        // builds it here from the same ledger and masker.
        var useCase = cashFlow ?? new CashFlowReport(ledger, masker);
        var result = await useCase.HandleAsync(query.Range.From, query.Range.To, ct);

        var rows = new List<IReadOnlyList<string>>();
        foreach (var line in result.Lines)
            rows.Add(Row(line.Section, line.Code, line.Name, Fmt(line.Amount)));
        rows.Add(Row(CashFlowReport.SectionOperating, string.Empty, "Net income (operating accounts)", Fmt(result.NetIncome)));
        rows.Add(Row(CashFlowReport.SectionWorkingCapital, string.Empty, "Total working capital change", Fmt(result.WorkingCapitalChange)));
        rows.Add(Row(CashFlowReport.SectionInvesting, string.Empty, "Total investing change", Fmt(result.InvestingChange)));
        rows.Add(Row(CashFlowReport.SectionFinancing, string.Empty, "Total financing change", Fmt(result.FinancingChange)));
        rows.Add(Row(CashFlowReport.SectionCash, string.Empty, "Total cash movement", Fmt(result.ActualCashChange)));
        rows.Add(Row(string.Empty, string.Empty, "Net change in cash (the sections add up to this)", Fmt(result.NetChangeInCash)));
        rows.Add(Row(string.Empty, string.Empty, "Actual change in cash (the cash accounts moved this)", Fmt(result.ActualCashChange)));
        rows.Add(Row(string.Empty, string.Empty, "Tie-out difference (must be 0.00)", Fmt(result.TieOutDifference)));
        if (result.TieOutError is { } tieOutError)
            rows.Add(Row(string.Empty, string.Empty, tieOutError, string.Empty));
        return new ReportData("cash-flow", "Cash flow", PeriodLabel(query),
            Cols("Section", "Code", "Name", "Amount"), rows);
    }

    /// <summary>
    /// BG-238: the reconciliation report. One row per account whose newest reconciliation
    /// marker is a finish — account, reconciled-through date, cleared line count, statement
    /// ending balance, difference — then one row per asset or liability account that still
    /// carries a balance in the range and has no finish marker. Account names are masked
    /// like every other report; the state is read back from the audit markers, never from
    /// roadmap copy.
    /// </summary>
    private async Task<ReportData> ReconciliationAsync(ReportQuery query, IReadOnlyList<Account> accounts,
        IReadOnlyList<LedgerLine> lines, CancellationToken ct)
    {
        var reconciled = await new Application.Reconciliation.ReconciliationSummary(ledger).ReconciledAccountsAsync(ct);
        var reconciledIds = reconciled.Select(r => r.AccountId).ToHashSet();
        var balances = SignedBalances(lines);

        var rows = new List<IReadOnlyList<string>>();
        foreach (var view in reconciled)
        {
            rows.Add(Row("Reconciled", view.Code, masker.Mask(view.Name),
                view.Through.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                view.ClearedLines.ToString(CultureInfo.InvariantCulture),
                Fmt(view.StatementEndingBalance), Fmt(view.Difference)));
        }

        foreach (var account in accounts
                     .Where(a => (a.Type is AccountType.Asset or AccountType.Liability)
                                 && balances.TryGetValue(a.Id, out var b) && b != 0m
                                 && !reconciledIds.Contains(a.Id))
                     .OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            rows.Add(Row("Not yet reconciled", account.Code, masker.Mask(account.Name),
                string.Empty, string.Empty, string.Empty, string.Empty));
        }

        if (rows.Count == 0)
        {
            rows.Add(Row(string.Empty, string.Empty,
                "No asset or liability account carries a balance in this range.",
                string.Empty, string.Empty, string.Empty, string.Empty));
        }

        return new ReportData("reconciliation", "Reconciliation", PeriodLabel(query),
            Cols("Section", "Code", "Name", "Reconciled through", "Cleared lines", "Statement ending balance", "Difference"),
            rows);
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
