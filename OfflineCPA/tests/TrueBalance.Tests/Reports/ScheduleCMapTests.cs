using Application.Charts;
using Application.Reports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using System.Text.Json;
using TrueBalance.Tests.Contract;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;
using TrueBalance.Tests.Vendors;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-136 / SC1: the Schedule C map report. Sole-proprietor books get the form layout
/// (Header, Status, To do, Excluded on purpose, Part I, Part II, Part V, computed lines
/// 7/28/29, tie-out); every other chart keeps the PR 159 layout. Meals are recorded at
/// 100% and deductible at the 50% share (IRS Pub 463, Schedule C line 24b).
/// </summary>
public class ScheduleCMapTests
{
    private const int Year = 2026;
    private static readonly DateTime Now = new(Year, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    private static readonly string[] DefaultOrder =
        { "SCHC-1", "SCHC-2", "SCHC-COGS", "SCHC-8", "SCHC-22", "SCHC-24B", "SCHC-27B", "SCHC-NONE" };

    private static readonly Dictionary<string, string> DefaultLabels = new()
    {
        ["SCHC-1"] = "Line 1: Gross receipts or sales",
        ["SCHC-2"] = "Line 2: Returns and allowances",
        ["SCHC-COGS"] = "Line 4: Cost of goods sold",
        ["SCHC-8"] = "Line 8: Advertising",
        ["SCHC-22"] = "Line 22: Supplies",
        ["SCHC-24B"] = "Line 24b: Deductible meals",
        ["SCHC-27B"] = "Line 27b: Other expenses",
        ["SCHC-NONE"] = "Not on a Schedule C line",
    };

    private static Account Acct(string code, string name, AccountType type, string? taxLineId = null, bool isMeals = false)
        => new() { Code = code, Name = name, Type = type, TaxLineId = taxLineId, IsMeals = isMeals };

    private static async Task Post(InMemoryLedgerStore store, Period period, params (Account Account, decimal Amount)[] lines)
    {
        var entry = JournalEntry.CreateDraft(Day, "Fake memo", period,
            lines.Select(l => Posting.Create(l.Account.Id, l.Amount, "Fake memo")).ToList(), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
    }

    [Fact]
    public async Task The_schedule_c_map_route_answers_over_HTTP()
    {
        var root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-map", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var host = await TestHost.OpenAsync(root);
            var response = await host.GetAsync($"/api/reports/schedule-c-map?year={Year}&format=json");
            Assert.Equal("Schedule C mapping by account", response.GetProperty("report").GetProperty("title").GetString());
            var columns = response.GetProperty("report").GetProperty("columns").EnumerateArray().Select(c => c.GetString()).ToArray();
            Assert.Contains("Deductible", columns);
            // The six PR 159 columns keep their indexes; Section is appended seventh.
            Assert.Equal(new[] { "Account", "Account name", "Tax line", "Line label", "Recorded", "Deductible", "Section" }, columns);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Every_account_names_its_line_and_meals_show_the_half_share()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var supplies = Acct("5000", "Fake Supplies", AccountType.Expense, "SCHC-22");
        var meals = Acct("5100", "Fake Meals", AccountType.Expense, "SCHC-24B", isMeals: true);
        var unmapped = Acct("5200", "Fake Unmapped", AccountType.Expense);
        var store = StoreWith(period, new[] { checking, sales, supplies, meals, unmapped });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (supplies, 100m), (checking, -100m));
        await Post(store, period, (meals, 80m), (checking, -80m));
        await Post(store, period, (unmapped, 40m), (checking, -40m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        // Category to line, with the recorded figure and the deductible share beside it.
        var salesRow = Assert.Single(rows, r => r[0] == "4000");
        Assert.Equal("SCHC-1", salesRow[2]);
        Assert.Equal("500.00", salesRow[4]);
        Assert.Equal("500.00", salesRow[5]);
        Assert.Equal("Part I", salesRow[6]);
        var mealsRow = Assert.Single(rows, r => r[0] == "5100");
        Assert.Equal("SCHC-24B", mealsRow[2]);
        Assert.Equal("80.00", mealsRow[4]);
        Assert.Equal("40.00", mealsRow[5]); // meals recorded at 100%, deductible at 50%
        Assert.Equal("Part II", mealsRow[6]);
        // An account with no line is named apart from the totals, in the To do section.
        var unmappedRow = Assert.Single(rows, r => r[0] == "5200");
        Assert.Equal("", unmappedRow[2]);
        Assert.Equal("Not on a tax line - assign a line", unmappedRow[3]);
        Assert.Equal("40.00", unmappedRow[4]);
        Assert.Equal("", unmappedRow[5]);
        Assert.Equal("To do", unmappedRow[6]);
        // One subtotal row per line with activity; unmapped money stays out of them.
        Assert.Equal("500.00", Assert.Single(rows, r => r[1] == "Subtotal" && r[2] == "SCHC-1")[5]);
        Assert.Equal("100.00", Assert.Single(rows, r => r[1] == "Subtotal" && r[2] == "SCHC-22")[5]);
        var mealsSubtotal = Assert.Single(rows, r => r[1] == "Subtotal" && r[2] == "SCHC-24B");
        Assert.Equal("80.00", mealsSubtotal[4]);
        Assert.Equal("40.00", mealsSubtotal[5]);
        // An unmapped account means the book is not ready for the CPA.
        Assert.Equal("Not ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
        // Computed form lines: 7 = 500 - 0 - 0; 28 = 100 + 40; 29 = 500 - 140.
        var line7 = Assert.Single(rows, r => r[2] == "SCHC-7");
        Assert.Equal("500.00", line7[4]);
        Assert.Equal("500.00", line7[5]);
        Assert.Equal("140.00", Assert.Single(rows, r => r[2] == "SCHC-28")[5]);
        Assert.Equal("360.00", Assert.Single(rows, r => r[2] == "SCHC-29")[5]);
        // The tie-out agrees with the form path even with an unmapped account present.
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
        // Header rows and the meals footnote keep their places.
        Assert.Contains(rows, r => r[6] == "Header" && r[1] == "Business name" && r[3] == "Fake Business");
        Assert.Contains(rows, r => r[6] == "Header" && r[3] == "Numbers can still change until you lock the year");
        Assert.Contains(rows, r => r[6] == "Note" && r[1].StartsWith("Meals are recorded at 100%", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Form_order_subtotals_and_the_line_7_28_29_math_follow_the_map()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var returns = Acct("4900", "Fake Returns", AccountType.Revenue, "SCHC-2");
        var cogs = Acct("5000", "Fake COGS", AccountType.Expense, "SCHC-COGS");
        var ads = Acct("5100", "Fake Advertising", AccountType.Expense, "SCHC-8");
        var supplies = Acct("5200", "Fake Supplies", AccountType.Expense, "SCHC-22");
        var meals = Acct("5300", "Fake Meals", AccountType.Expense, "SCHC-24B", isMeals: true);
        var store = StoreWith(period, new[] { checking, sales, returns, cogs, ads, supplies, meals });

        await Post(store, period, (checking, 1000m), (sales, -1000m));
        await Post(store, period, (returns, 50m), (checking, -50m));
        await Post(store, period, (cogs, 200m), (checking, -200m));
        await Post(store, period, (ads, 30m), (checking, -30m));
        await Post(store, period, (supplies, 100m), (checking, -100m));
        await Post(store, period, (meals, 80m), (checking, -80m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        int IndexOf(Func<IReadOnlyList<string>, bool> pick) => rows.FindIndex(r => pick(r));

        // Part I walks the map order: account rows, then that line's subtotal, then line 7.
        var salesRow = IndexOf(r => r[0] == "4000");
        var salesSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-1");
        var returnsRow = IndexOf(r => r[0] == "4900");
        var returnsSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-2");
        var cogsRow = IndexOf(r => r[0] == "5000");
        var cogsSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS");
        var line7 = IndexOf(r => r[2] == "SCHC-7");
        var adsRow = IndexOf(r => r[0] == "5100");
        var adsSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-8");
        var suppliesRow = IndexOf(r => r[0] == "5200");
        var suppliesSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-22");
        var mealsRow = IndexOf(r => r[0] == "5300");
        var mealsSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-24B");
        var line28 = IndexOf(r => r[2] == "SCHC-28");
        var line29 = IndexOf(r => r[2] == "SCHC-29");
        Assert.True(salesRow < salesSubtotal && salesSubtotal < returnsRow && returnsRow < returnsSubtotal
            && returnsSubtotal < cogsRow && cogsRow < cogsSubtotal && cogsSubtotal < line7
            && line7 < adsRow && adsRow < adsSubtotal && adsSubtotal < suppliesRow && suppliesRow < suppliesSubtotal
            && suppliesSubtotal < mealsRow && mealsRow < mealsSubtotal && mealsSubtotal < line28 && line28 < line29,
            "rows must follow the map line order with one subtotal per line");

        // One subtotal per line with activity; SCHC-27B has none, so it shows dimmed with no subtotal.
        Assert.Equal(6, rows.Count(r => r[1] == "Subtotal"));
        var emptyLine = Assert.Single(rows, r => r[2] == "SCHC-27B");
        Assert.Equal("", emptyLine[4]);
        Assert.NotEqual("Subtotal", emptyLine[1]);

        // SCHC-2 is contra-revenue: the form subtracts line 2, so its amounts show positive.
        var contraRow = Assert.Single(rows, r => r[0] == "4900");
        Assert.Equal("50.00", contraRow[4]);
        Assert.Equal("50.00", contraRow[5]);
        Assert.Equal("50.00", rows[returnsSubtotal][4]);

        // Line 7 = 1000 - 50 - 200; line 28 = 30 + 100 + 40 (meals at the half share); line 29 = 750 - 170.
        Assert.Equal("750.00", rows[line7][4]);
        Assert.Equal("750.00", rows[line7][5]);
        Assert.Equal("170.00", rows[line28][5]);
        Assert.Equal("580.00", rows[line29][5]);

        // Fully mapped books tie out to the penny.
        Assert.Equal("Ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
    }

    [Fact]
    public async Task Line_4_and_line_13_carry_the_preparer_notes_from_the_approved_mockup()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var cogs = Acct("5000", "Fake COGS", AccountType.Expense, "SCHC-COGS");
        var depreciation = Acct("5400", "Fake Depreciation", AccountType.Expense, "SCHC-13");
        var store = StoreWith(period, new[] { checking, cogs, depreciation });

        await Post(store, period, (cogs, 200m), (checking, -200m));
        await Post(store, period, (depreciation, 60m), (checking, -60m));

        var order = new[] { "SCHC-COGS", "SCHC-13", "SCHC-NONE" };
        var labels = new Dictionary<string, string>
        {
            ["SCHC-COGS"] = "Line 4: Cost of goods sold",
            ["SCHC-13"] = "Line 13: Depreciation and section 179 expense deduction",
            ["SCHC-NONE"] = "Not on a Schedule C line",
        };
        var report = await UseCase(store, new SolePropTaxMaps(order, labels))
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        // Mockup rev 3, OK'd by the owner: each note sits directly under its line's subtotal.
        var cogsSubtotal = rows.FindIndex(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS");
        var cogsNote = rows.FindIndex(r => r[1] == "Part III detail is completed by your preparer for now (TD-084).");
        var depSubtotal = rows.FindIndex(r => r[1] == "Subtotal" && r[2] == "SCHC-13");
        var depNote = rows.FindIndex(r => r[1] == "Book depreciation from your books; your preparer figures tax depreciation on Form 4562.");
        Assert.True(cogsSubtotal >= 0 && cogsNote == cogsSubtotal + 1, "the line 4 note follows the line 4 subtotal");
        Assert.True(depSubtotal >= 0 && depNote == depSubtotal + 1, "the line 13 note follows the line 13 subtotal");
        Assert.Equal("Note", rows[cogsNote][6]);
        Assert.Equal("Note", rows[depNote][6]);
    }

    [Fact]
    public async Task Part_V_itemizes_each_27b_account_and_feeds_the_part_II_subtotal()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var otherA = Acct("6200", "Fake Other A", AccountType.Expense, "SCHC-27B");
        var otherB = Acct("6250", "Fake Other B", AccountType.Expense, "SCHC-27B");
        var store = StoreWith(period, new[] { checking, sales, otherA, otherB });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (otherA, 60m), (checking, -60m));
        await Post(store, period, (otherB, 40m), (checking, -40m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        // Each 27b account gets its own Part V row, and none is listed under Part II.
        var rowA = Assert.Single(rows, r => r[0] == "6200" && r[6] == "Part V");
        Assert.Equal("SCHC-27B", rowA[2]);
        Assert.Equal("60.00", rowA[4]);
        Assert.Equal("60.00", rowA[5]);
        Assert.Equal("40.00", Assert.Single(rows, r => r[0] == "6250" && r[6] == "Part V")[4]);
        Assert.DoesNotContain(rows, r => (r[0] == "6200" || r[0] == "6250") && r[6] == "Part II");

        // The Part V total feeds the SCHC-27B subtotal row inside Part II.
        var partVTotal = Assert.Single(rows, r => r[1] == "Part V total - feeds line 27b");
        Assert.Equal("100.00", partVTotal[4]);
        Assert.Equal("100.00", partVTotal[5]);
        Assert.Equal("Part V", partVTotal[6]);
        var subtotal27B = Assert.Single(rows, r => r[1] == "Subtotal" && r[2] == "SCHC-27B");
        Assert.Equal("Part II", subtotal27B[6]);
        Assert.Equal("100.00", subtotal27B[4]);
        Assert.Equal("100.00", subtotal27B[5]);

        // Line 28 carries the 27b total; line 29 = 500 - 100; the tie-out still agrees.
        Assert.Equal("100.00", Assert.Single(rows, r => r[2] == "SCHC-28")[5]);
        Assert.Equal("400.00", Assert.Single(rows, r => r[2] == "SCHC-29")[5]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
    }

    [Fact]
    public async Task Tie_out_step_c_adds_back_unmapped_expenses_and_subtracts_unmapped_income()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var unmappedExpense = Acct("5900", "Fake Unmapped Expense", AccountType.Expense);
        var unmappedIncome = Acct("4100", "Fake Unmapped Income", AccountType.Revenue);
        var store = StoreWith(period, new[] { checking, sales, unmappedExpense, unmappedIncome });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (unmappedExpense, 40m), (checking, -40m));
        await Post(store, period, (checking, 100m), (unmappedIncome, -100m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        // Step c = unmappedExpenses - unmappedIncome = 40 - 100, and it may be negative.
        Assert.Equal("-60.00", Assert.Single(rows,
            r => r[3] == "Add back items not on a Schedule C line yet (unmapped accounts)")[4]);
        Assert.Equal("560.00", Assert.Single(rows,
            r => r[3].StartsWith("Books P&L net income for the same period", StringComparison.Ordinal))[4]);
        Assert.Equal("500.00", Assert.Single(rows, r => r[3] == "Line 29 per this tie-out")[4]);
        Assert.Equal("500.00", Assert.Single(rows, r => r[3] == "Line 29 on the report above (form path)")[4]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);

        // Both unmapped accounts are named in To do and the book is not ready.
        Assert.Single(rows, r => r[0] == "5900" && r[6] == "To do");
        Assert.Single(rows, r => r[0] == "4100" && r[6] == "To do");
        Assert.Equal("Not ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
    }

    [Fact]
    public async Task An_unmapped_account_is_not_ready_until_it_gets_a_line()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var supplies = Acct("5000", "Fake Supplies", AccountType.Expense);
        var store = StoreWith(period, new[] { checking, sales, supplies });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (supplies, 100m), (checking, -100m));

        var before = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.Single(before.Report.Rows, r => r[0] == "5000" && r[6] == "To do");
        Assert.Equal("Not ready for your CPA", Assert.Single(before.Report.Rows, r => r[6] == "Status")[1]);

        // Assigning a line resolves the account: no To do row, ready status, Part II row and subtotal.
        supplies.TaxLineId = "SCHC-22";
        var after = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.DoesNotContain(after.Report.Rows, r => r[0] == "5000" && r[6] == "To do");
        Assert.Equal("Ready for your CPA", Assert.Single(after.Report.Rows, r => r[6] == "Status")[1]);
        var suppliesRow = Assert.Single(after.Report.Rows, r => r[0] == "5000" && r[6] == "Part II");
        Assert.Equal("SCHC-22", suppliesRow[2]);
        Assert.Equal("100.00", Assert.Single(after.Report.Rows, r => r[1] == "Subtotal" && r[2] == "SCHC-22")[5]);
    }

    [Fact]
    public async Task Balance_sheet_accounts_are_excluded_on_purpose_with_their_own_labels()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var loan = Acct("2000", "Fake Loan", AccountType.Liability);
        var equity = Acct("3000", "Fake Owner Equity", AccountType.Equity);
        var equipment = Acct("1500", "Fake Equipment", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var store = StoreWith(period, new[] { checking, loan, equity, equipment, sales });

        await Post(store, period, (equity, 200m), (checking, -200m));   // owner draw
        await Post(store, period, (checking, 300m), (loan, -300m));     // borrowing
        await Post(store, period, (equipment, 150m), (checking, -150m)); // asset purchase
        await Post(store, period, (checking, 500m), (sales, -500m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        var equityRow = Assert.Single(rows, r => r[0] == "3000" && r[6] == "Excluded on purpose");
        Assert.Equal("Owner draws and contributions - not on Schedule C", equityRow[3]);
        Assert.Equal("200.00", equityRow[4]);
        var loanRow = Assert.Single(rows, r => r[0] == "2000" && r[6] == "Excluded on purpose");
        Assert.Equal("Loan principal and borrowing - not an expense", loanRow[3]);
        Assert.Equal("-300.00", loanRow[4]);
        var assetRow = Assert.Single(rows, r => r[0] == "1500" && r[6] == "Excluded on purpose");
        Assert.Equal("Equipment and other asset purchases - goes to depreciation, preparer to handle", assetRow[3]);
        Assert.Equal("150.00", assetRow[4]);
        Assert.Contains(rows, r => r[1] == "Transfers between your own accounts are not income or expense.");

        // Balance-sheet accounts are never unmapped, so they never block readiness.
        Assert.Equal("Ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
        Assert.DoesNotContain(rows, r => r[6] == "To do");
    }

    [Fact]
    public async Task An_unlocked_year_warns_that_numbers_can_still_change()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var store = StoreWith(period, new[] { checking, sales });
        await Post(store, period, (checking, 100m), (sales, -100m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));

        Assert.Contains(report.Report.Rows, r => r[6] == "Header" && r[3] == "Numbers can still change until you lock the year");
        Assert.DoesNotContain(report.Report.Rows, r => r[3] == "The year is locked");
    }

    [Fact]
    public async Task A_year_locked_through_december_31_reports_as_locked()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var store = StoreWith(period, new[] { checking, sales });
        await Post(store, period, (checking, 100m), (sales, -100m));
        // Posting into a locked period is refused, so the lock comes after the posts.
        period.Lock(Now);

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));

        Assert.Contains(report.Report.Rows, r => r[6] == "Header" && r[3] == "The year is locked");
        Assert.DoesNotContain(report.Report.Rows, r => r[3] == "Numbers can still change until you lock the year");
    }

    [Fact]
    public async Task Drill_down_by_line_returns_only_that_lines_accounts_rows()
    {
        var root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-drill", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var host = await TestHost.OpenAsync(root);
            var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().ToList();
            Guid IdOf(string code) => accounts.First(a => a.GetProperty("code").GetString() == code)
                .GetProperty("accountId").GetGuid();
            var supplies = IdOf("5800"); // SCHC-22 in the seeded sole-proprietor chart
            var meals = IdOf("6000");    // SCHC-24B
            var checking = IdOf("1000");

            await PostEntry(host, "2026-03-05", "Fake supplies memo", (supplies, 100m), (checking, -100m));
            await PostEntry(host, "2026-03-06", "Fake meals memo", (meals, 80m), (checking, -80m));

            var response = await host.GetAsync($"/api/reports/schedule-c-map/drill-down?year={Year}&line=SCHC-22");
            // Columns mirror the general ledger report.
            Assert.Equal(new[] { "Date", "Entry", "Memo", "Account", "Account name", "Debit", "Credit", "Reference", "Status", "Reverses" },
                response.GetProperty("columns").EnumerateArray().Select(c => c.GetString()).ToArray());
            // Only the supplies account's own ledger line comes back, not the meals or checking legs.
            var row = Assert.Single(response.GetProperty("rows").EnumerateArray());
            Assert.Equal("2026-03-05", row[0].GetString());
            Assert.Equal("5800", row[3].GetString());
            Assert.Equal("100.00", row[5].GetString());
            Assert.Equal("0.00", row[6].GetString());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Drill_down_by_account_returns_that_accounts_rows_and_masks_the_memo()
    {
        var root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-drill", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var host = await TestHost.OpenAsync(root);
            var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().ToList();
            Guid IdOf(string code) => accounts.First(a => a.GetProperty("code").GetString() == code)
                .GetProperty("accountId").GetGuid();
            var meals = IdOf("6000");
            var checking = IdOf("1000");

            await PostEntry(host, "2026-03-06", $"Fake meals memo {FakePii.Email}", (meals, 80m), (checking, -80m));

            using var response = await host.GetResponseAsync($"/api/reports/schedule-c-map/drill-down?year={Year}&account=6000");
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync();
            // The memo is free text, so the raw fake email must never reach the wire.
            Assert.DoesNotContain(FakePii.Email, text);
            using var json = JsonDocument.Parse(text);
            var row = Assert.Single(json.RootElement.GetProperty("rows").EnumerateArray());
            Assert.Equal("6000", row[3].GetString());
            Assert.Equal("80.00", row[5].GetString());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Drill_down_honours_a_month_range_like_the_main_route()
    {
        var root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-drill", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var host = await TestHost.OpenAsync(root);
            var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().ToList();
            Guid IdOf(string code) => accounts.First(a => a.GetProperty("code").GetString() == code)
                .GetProperty("accountId").GetGuid();
            var supplies = IdOf("5800");
            var checking = IdOf("1000");

            await PostEntry(host, "2026-02-10", "Fake February memo", (supplies, 40m), (checking, -40m));
            await PostEntry(host, "2026-03-05", "Fake March memo", (supplies, 100m), (checking, -100m));

            // The screen passes the same range query it used for the report; a month must
            // drill into that month, not the whole year.
            var march = await host.GetAsync($"/api/reports/schedule-c-map/drill-down?year={Year}&month=3&line=SCHC-22");
            var row = Assert.Single(march.GetProperty("rows").EnumerateArray());
            Assert.Equal("2026-03-05", row[0].GetString());

            var february = await host.GetAsync($"/api/reports/schedule-c-map/drill-down?year={Year}&month=2&line=SCHC-22");
            var febRow = Assert.Single(february.GetProperty("rows").EnumerateArray());
            Assert.Equal("2026-02-10", febRow[0].GetString());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Drill_down_rejects_both_neither_and_unknown_filters()
    {
        var root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-drill", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var host = await TestHost.OpenAsync(root);

            using var both = await host.GetResponseAsync($"/api/reports/schedule-c-map/drill-down?year={Year}&line=SCHC-22&account=5800");
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, both.StatusCode);
            using var neither = await host.GetResponseAsync($"/api/reports/schedule-c-map/drill-down?year={Year}");
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, neither.StatusCode);
            using var unknownLine = await host.GetResponseAsync($"/api/reports/schedule-c-map/drill-down?year={Year}&line=SCHC-99");
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, unknownLine.StatusCode);
            using var unknownAccount = await host.GetResponseAsync($"/api/reports/schedule-c-map/drill-down?year={Year}&account=9999");
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, unknownAccount.StatusCode);
            // The error answers as masked JSON, not a raw exception.
            Assert.Contains("error", await unknownLine.Content.ReadAsStringAsync());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task The_csv_export_carries_the_new_rows_and_escapes_formula_cells()
    {
        var root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-csv", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var host = await TestHost.OpenAsync(root);
            // A business name a spreadsheet would read as a formula; setup records it again.
            await host.PostAsync("/api/books/setup", new { kind = "sole-proprietor", businessName = "=Fake Business" });
            var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().ToList();
            Guid IdOf(string code) => accounts.First(a => a.GetProperty("code").GetString() == code)
                .GetProperty("accountId").GetGuid();
            await PostEntry(host, "2026-03-05", "Fake memo", (IdOf("5800"), 100m), (IdOf("1000"), -100m));

            using var response = await host.GetResponseAsync($"/api/reports/schedule-c-map?year={Year}&format=csv");
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
            var csv = await response.Content.ReadAsStringAsync();
            Assert.Contains("Section", csv);
            Assert.Contains("Subtotal", csv);
            Assert.Contains("Ready for your CPA", csv);
            Assert.Contains("Books P&L net income for the same period", csv);
            Assert.Contains("Difference", csv);
            // OWASP CSV injection: a cell starting with = gets the leading single-quote prefix.
            Assert.Contains("'=Fake Business", csv);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Other_charts_keep_the_PR_159_layout_byte_for_byte()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var store = StoreWith(period, new[] { checking, sales });
        await Post(store, period, (checking, 500m), (sales, -500m));

        var report = await UseCase(store, new SolePropTaxMaps(), new SCorpSettings())
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));

        Assert.Equal("Tax-line mapping by account", report.Report.Title);
        Assert.Equal(new[] { "Account", "Account name", "Tax line", "Line label", "Recorded", "Deductible" }, report.Report.Columns);
        Assert.All(report.Report.Rows, r => Assert.Equal(6, r.Count));
        Assert.Contains(report.Report.Rows, r => r[1].StartsWith("Line total:", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Report.Rows, r => r[1] == "Subtotal");
    }

    private static async Task PostEntry(TestHost host, string date, string memo, params (Guid AccountId, decimal Amount)[] lines)
    {
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date,
            memo,
            lines = lines.Select(l => new { accountId = l.AccountId, amount = l.Amount }).ToArray(),
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");
    }

    private static BuildReport UseCase(InMemoryLedgerStore store, SolePropTaxMaps? maps = null,
        Application.Interfaces.IBookSettingsStore? settings = null)
    {
        var taxMaps = maps ?? new SolePropTaxMaps();
        return new BuildReport(store, new FakeImportStore(), settings ?? new SolePropSettings(), taxMaps, new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Application.Vendors.Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), taxMaps));
    }

    private sealed class SCorpSettings : Application.Interfaces.IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken ct = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = Year });
    }

    private sealed class SolePropSettings : Application.Interfaces.IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken ct = default)
            => Task.FromResult<BookSettings?>(new BookSettings
            {
                Chart = "sole-proprietor",
                TaxYear = Year,
                BusinessName = "Fake Business",
                AccountingBasis = "cash",
            });
    }

    private sealed class SolePropTaxMaps : Application.Interfaces.ITaxMapCatalog
    {
        private readonly IReadOnlyList<string> _order;
        private readonly IReadOnlyDictionary<string, string> _labels;
        private readonly IReadOnlyDictionary<string, string> _accountLines;

        public SolePropTaxMaps(IReadOnlyList<string>? order = null,
            IReadOnlyDictionary<string, string>? labels = null,
            IReadOnlyDictionary<string, string>? accountLines = null)
        {
            _order = order ?? DefaultOrder;
            _labels = labels ?? DefaultLabels;
            _accountLines = accountLines ?? new Dictionary<string, string>();
        }

        public TaxMap Find(string chart, int taxYear) => new(
            chart, taxYear, _order, _order.ToHashSet(), _accountLines, _labels);

        public int LatestYear(string chart) => Year;
        public IReadOnlyList<int> YearsFor(string chart) => new[] { Year };
        public decimal Form1099Threshold(int taxYear) => 2000m;
        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 2000m;
            sourceUrl = "https://www.irs.gov/pub/irs-pdf/i1099mec.pdf";
            return taxYear == Year;
        }
    }
}
