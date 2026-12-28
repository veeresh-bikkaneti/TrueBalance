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
/// BG-136 / SC1 + SC1b: the Schedule C map report. Sole-proprietor books get the form layout
/// (Header, Headline, Status, To do, Excluded on purpose, Part I with the computed lines
/// 3/5/7, Part II, Part V, computed lines 28/29, tie-out, Warning and Note rows); every other
/// chart keeps the PR 159 layout. Meals are recorded at 100% and deductible at the 50% share
/// (IRS Pub 463, Schedule C line 24b).
/// </summary>
public class ScheduleCMapTests
{
    private const int Year = 2026;
    private static readonly DateTime Now = new(Year, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    private static readonly string[] DefaultOrder =
        { "SCHC-1", "SCHC-2", "SCHC-COGS", "SCHC-6", "SCHC-8", "SCHC-22", "SCHC-24B", "SCHC-27B", "SCHC-NONE" };

    private static readonly Dictionary<string, string> DefaultLabels = new()
    {
        ["SCHC-1"] = "Line 1: Gross receipts or sales",
        ["SCHC-2"] = "Line 2: Returns and allowances",
        ["SCHC-COGS"] = "Line 4: Cost of goods sold",
        ["SCHC-6"] = "Line 6: Other income, including federal and state gasoline or fuel tax credit or refund",
        ["SCHC-8"] = "Line 8: Advertising",
        ["SCHC-22"] = "Line 22: Supplies (not included in Part III)",
        ["SCHC-24B"] = "Line 24b: Deductible meals",
        ["SCHC-27B"] = "Line 27b: Other expenses (from line 48)",
        ["SCHC-NONE"] = "Not on a Schedule C line",
    };

    private static Account Acct(string code, string name, AccountType type, string? taxLineId = null, bool isMeals = false,
        AccountKind? kind = null)
        => new() { Code = code, Name = name, Type = type, TaxLineId = taxLineId, IsMeals = isMeals, Kind = kind };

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
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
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
        Assert.Equal("See what's in Fake Unmapped, then pick a line", unmappedRow[3]);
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
        // Computed form lines: 3 = 500 - 0; 5 = 500 - 0; 7 = 500 + 0; 28 = 100 + 40; 29 = 500 - 140.
        Assert.Equal("500.00", Assert.Single(rows, r => r[2] == "SCHC-3")[5]);
        Assert.Equal("500.00", Assert.Single(rows, r => r[2] == "SCHC-5")[5]);
        var line7 = Assert.Single(rows, r => r[2] == "SCHC-7");
        Assert.Equal("500.00", line7[4]);
        Assert.Equal("500.00", line7[5]);
        var line28Row = Assert.Single(rows, r => r[2] == "SCHC-28");
        var line29Row = Assert.Single(rows, r => r[2] == "SCHC-29");
        Assert.Equal("140.00", line28Row[5]);
        Assert.Equal("360.00", line29Row[5]);
        // While unmapped, the headline is a draft and lines 28/29 carry the not-final marker.
        var headline = Assert.Single(rows, r => r[6] == "Headline");
        Assert.Equal("Draft line 29, before 1 unmapped account(s) ($40.00)", headline[3]);
        Assert.EndsWith(" (not final)", line28Row[3]);
        Assert.EndsWith(" (not final)", line29Row[3]);
        // The tie-out agrees with the form path even with an unmapped account present, and opens
        // with one plain sentence built from the real numbers.
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
        Assert.Contains(rows, r => r[6] == "Tie-out" && r[3] ==
            "Your books show $280.00 profit; the form shows $360.00 because half of meals don't count (+$40.00) and 1 account(s) aren't on a line yet (+$40.00).");
        // Note rows sit under their lines; the excluded list sums by category.
        Assert.Contains(rows, r => r[6] == "Note" && r[1] == "Compare with the 1099-NEC and 1099-K forms you received.");
        Assert.Contains(rows, r => r[6] == "Note" && r[1] == "Usually 50%; 80% for DOT hours-of-service workers; preparer confirms.");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Money you took out - not on Schedule C" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Money you put in - not on Schedule C" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Loan money received" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Loan principal" && r[4] == "none found");
        // The checking account is kind Bank, so it lands on the bank row, not equipment.
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Money in your bank accounts - not income or expense" && r[4] == "280.00");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Equipment and other asset purchases - goes to depreciation, preparer to handle" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Not sure what this is - not on Schedule C" && r[4] == "none found");
        // Header rows and the meals footnote keep their places.
        Assert.Contains(rows, r => r[6] == "Header" && r[1] == "Business name" && r[3] == "Fake Business");
        Assert.Contains(rows, r => r[6] == "Header" && r[1] == "Basis as recorded; your preparer confirms line F." && r[3] == "cash");
        Assert.Contains(rows, r => r[6] == "Header" && r[3] == "Numbers can still change until you lock the year");
        Assert.Contains(rows, r => r[6] == "Note" && r[1].StartsWith("Meals are recorded at 100%", StringComparison.Ordinal));
        Assert.Contains(rows, r => r[6] == "Final Note" && r[1] == "Keep receipts, invoices, deposit slips and canceled checks, generally for 3 years (IRS Pub 583). Keep employment tax records for at least 4 years after filing the 4th quarter for the year (IRS employment tax recordkeeping).");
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
        period.Lock(Now); // BG-154: readiness needs the year locked.

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        int IndexOf(Func<IReadOnlyList<string>, bool> pick) => rows.FindIndex(r => pick(r));

        // Part I walks the map order: account rows, then that line's subtotal, with the computed
        // lines 3, 5 and 7 interleaved in form order, then line 7 before Part II.
        var salesRow = IndexOf(r => r[0] == "4000");
        var salesSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-1");
        var returnsRow = IndexOf(r => r[0] == "4900");
        var returnsSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-2");
        var line3 = IndexOf(r => r[2] == "SCHC-3");
        var cogsRow = IndexOf(r => r[0] == "5000");
        var cogsSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS");
        var line5 = IndexOf(r => r[2] == "SCHC-5");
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
            && returnsSubtotal < line3 && line3 < cogsRow && cogsRow < cogsSubtotal && cogsSubtotal < line5
            && line5 < line7 && line7 < adsRow && adsRow < adsSubtotal && adsSubtotal < suppliesRow && suppliesRow < suppliesSubtotal
            && suppliesSubtotal < mealsRow && mealsRow < mealsSubtotal && mealsSubtotal < line28 && line28 < line29,
            "rows must follow the map line order with one subtotal per line and the computed lines in form order");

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

        // Line 3 = 1000 - 50; line 5 = 950 - 200; line 7 = 750 + 0;
        // line 28 = 30 + 100 + 40 (meals at the half share); line 29 = 750 - 170.
        Assert.Equal("950.00", rows[line3][4]);
        Assert.Equal("950.00", rows[line3][5]);
        Assert.Equal("Line 3: Subtract line 2 from line 1", rows[line3][3]);
        Assert.Equal("750.00", rows[line5][4]);
        Assert.Equal("750.00", rows[line5][5]);
        Assert.Equal("Line 5: Gross profit. Subtract line 4 from line 3", rows[line5][3]);
        Assert.Equal("750.00", rows[line7][4]);
        Assert.Equal("750.00", rows[line7][5]);
        Assert.Equal("Line 7: Gross income. Add lines 5 and 6", rows[line7][3]);
        Assert.Equal("170.00", rows[line28][5]);
        Assert.Equal("580.00", rows[line29][5]);

        // Fully mapped books tie out to the penny, show the plain headline and no not-final marker.
        Assert.Equal("Ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
        Assert.Equal("Line 29: $580.00", Assert.Single(rows, r => r[6] == "Headline")[3]);
        Assert.DoesNotContain(rows, r => r[2] is "SCHC-28" or "SCHC-29" && r[3].EndsWith(" (not final)", StringComparison.Ordinal));
        // The tie-out sentence drops the zero-amount unmapped clause.
        Assert.Contains(rows, r => r[6] == "Tie-out" && r[3] ==
            "Your books show $540.00 profit; the form shows $580.00 because half of meals don't count (+$40.00).");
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
        // SC1b: the line 4 note now names the line 42 equality; the line 13 Form 4562 note is unchanged.
        var cogsSubtotal = rows.FindIndex(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS");
        var cogsNote = rows.FindIndex(r => r[1] == "Line 4 equals line 42. If you keep inventory, fill in Part III below; until then this is what you posted.");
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

        // The Part V total is line 48 and feeds the SCHC-27B subtotal row inside Part II.
        var partVTotal = Assert.Single(rows, r => r[1] == "Part V total (line 48) - feeds line 27b");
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
        // With no meals and nothing unmapped, both sentence clauses drop out.
        Assert.Equal("Line 29: $400.00", Assert.Single(rows, r => r[6] == "Headline")[3]);
        Assert.Contains(rows, r => r[6] == "Tie-out" && r[3] == "Your books show $400.00 profit; the form shows $400.00.");
    }

    [Fact]
    public async Task Tie_out_step_c_adds_back_unmapped_expenses_and_subtracts_unmapped_income()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var unmappedExpense = Acct("5900", "Fake Unmapped Expense", AccountType.Expense);
        var unmappedIncome = Acct("4950", "Fake Unmapped Income", AccountType.Revenue);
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
        Assert.Single(rows, r => r[0] == "4950" && r[6] == "To do");
        Assert.Equal("Not ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
        // The draft headline uses the same add-back sign convention as the tie-out sentence
        // (unmapped expenses minus unmapped income); the sentence drops the zero-amount meals
        // clause and signs the unmapped clause explicitly.
        Assert.Equal("Draft line 29, before 2 unmapped account(s) ($-60.00)",
            Assert.Single(rows, r => r[6] == "Headline")[3]);
        Assert.Contains(rows, r => r[6] == "Tie-out" && r[3] ==
            "Your books show $560.00 profit; the form shows $500.00 because 2 account(s) aren't on a line yet (-$60.00).");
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
        period.Lock(Now); // BG-154: readiness needs the year locked.

        var before = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.Single(before.Report.Rows, r => r[0] == "5000" && r[6] == "To do");
        Assert.Equal("Not ready for your CPA", Assert.Single(before.Report.Rows, r => r[6] == "Status")[1]);
        // Draft state: headline names the unmapped count and net amount, lines 28/29 are marked.
        Assert.Equal("Draft line 29, before 1 unmapped account(s) ($100.00)",
            Assert.Single(before.Report.Rows, r => r[6] == "Headline")[3]);
        Assert.EndsWith(" (not final)", Assert.Single(before.Report.Rows, r => r[2] == "SCHC-28")[3]);
        Assert.EndsWith(" (not final)", Assert.Single(before.Report.Rows, r => r[2] == "SCHC-29")[3]);

        // Assigning a line resolves the account: no To do row, ready status, Part II row and subtotal.
        supplies.TaxLineId = "SCHC-22";
        var after = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.DoesNotContain(after.Report.Rows, r => r[0] == "5000" && r[6] == "To do");
        Assert.Equal("Ready for your CPA", Assert.Single(after.Report.Rows, r => r[6] == "Status")[1]);
        // Ready state: plain headline, no not-final marker.
        Assert.Equal("Line 29: $400.00", Assert.Single(after.Report.Rows, r => r[6] == "Headline")[3]);
        Assert.DoesNotContain(after.Report.Rows, r => r[2] is "SCHC-28" or "SCHC-29" && r[3].EndsWith(" (not final)", StringComparison.Ordinal));
        var suppliesRow = Assert.Single(after.Report.Rows, r => r[0] == "5000" && r[6] == "Part II");
        Assert.Equal("SCHC-22", suppliesRow[2]);
        Assert.Equal("100.00", Assert.Single(after.Report.Rows, r => r[1] == "Subtotal" && r[2] == "SCHC-22")[5]);
    }

    [Fact]
    public async Task Balance_sheet_accounts_are_excluded_on_purpose_by_their_seeded_kind()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var card = Acct("2300", "Fake Credit Card", AccountType.Liability, kind: AccountKind.CreditCard);
        var payroll = Acct("2230", "Fake Payroll Tax Payable", AccountType.Liability, kind: AccountKind.PayrollLiability);
        var payable = Acct("2100", "Fake Bills Payable", AccountType.Liability, kind: AccountKind.Payable);
        var receivable = Acct("1100", "Fake Receivables", AccountType.Asset, kind: AccountKind.Receivable);
        var accumulated = Acct("1510", "Fake Accumulated Depreciation", AccountType.Asset, kind: AccountKind.AccumulatedDepreciation);
        var equipment = Acct("1500", "Fake Equipment", AccountType.Asset, kind: AccountKind.FixedAsset);
        var draws = Acct("3200", "Fake Owner Draws", AccountType.Equity, kind: AccountKind.OwnerDraws);
        var contributions = Acct("3300", "Fake Owner Contributions", AccountType.Equity, kind: AccountKind.OwnerContributions);
        var loan = Acct("2000", "Fake Loan", AccountType.Liability, kind: AccountKind.Loan);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var store = StoreWith(period, new[]
            { checking, card, payroll, payable, receivable, accumulated, equipment, draws, contributions, loan, sales });

        await Post(store, period, (checking, 1000m), (sales, -1000m));       // sales
        await Post(store, period, (checking, 80m), (card, -80m));            // card purchase on credit
        await Post(store, period, (checking, 50m), (payroll, -50m));         // payroll tax withheld
        await Post(store, period, (checking, 70m), (payable, -70m));         // bill received
        await Post(store, period, (receivable, 120m), (checking, -120m));   // customer owes us
        await Post(store, period, (checking, 30m), (accumulated, -30m));     // depreciation taken
        await Post(store, period, (equipment, 150m), (checking, -150m));     // fixed-asset purchase
        await Post(store, period, (draws, 200m), (checking, -200m));         // owner draw
        await Post(store, period, (checking, 400m), (contributions, -400m)); // owner contribution
        await Post(store, period, (checking, 300m), (loan, -300m));          // loan money received
        period.Lock(Now); // BG-154: readiness needs the year locked.

        // Accrual basis: on cash basis the open payable and receivable would keep the report a
        // draft (BG-153), which is that rule's own test, not this one.
        var report = await UseCase(store, settings: new SolePropSettings("accrual"))
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        string AmountOf(string label) => Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == label)[4];

        // Every kind row appears with its exact label and its own summed amount.
        Assert.Equal("1460.00", AmountOf("Money in your bank accounts - not income or expense"));
        Assert.Equal("120.00", AmountOf("Money customers owe you - not on Schedule C"));
        Assert.Equal("none found", AmountOf("Inventory movement - counted in cost of goods sold, Part III"));
        // The equipment row carries only the fixed-asset debit movement.
        Assert.Equal("150.00", AmountOf("Equipment and other asset purchases - goes to depreciation, preparer to handle"));
        Assert.Equal("none found", AmountOf("Fixed assets sold or retired - preparer to handle"));
        Assert.Equal("30.00", AmountOf("Accumulated depreciation - not on Schedule C"));
        // Credit card, payable and payroll liability sit on their own rows, never on the loan rows.
        Assert.Equal("80.00", AmountOf("Credit card balances - not on Schedule C"));
        Assert.Equal("70.00", AmountOf("Bills you owe - not on Schedule C"));
        Assert.Equal("50.00", AmountOf("Payroll liabilities - not on Schedule C"));
        Assert.Equal("300.00", AmountOf("Loan money received"));
        Assert.Equal("none found", AmountOf("Loan principal"));
        // Draws and contributions are two separate rows with their own amounts.
        Assert.Equal("200.00", AmountOf("Money you took out - not on Schedule C"));
        Assert.Equal("400.00", AmountOf("Money you put in - not on Schedule C"));
        // Every balance-sheet account here has a kind, so the not-sure row is empty.
        Assert.Equal("none found", AmountOf("Not sure what this is - not on Schedule C"));
        Assert.Contains(rows, r => r[1] == "Transfers between your own accounts are not income or expense.");
        // No per-account rows remain in the excluded list.
        Assert.DoesNotContain(rows, r => r[6] == "Excluded on purpose" && r[0] is "3000" or "2000" or "1500" or "1000");

        // Balance-sheet accounts are never unmapped, so they never block readiness.
        Assert.Equal("Ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
        Assert.DoesNotContain(rows, r => r[6] == "To do");
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
    }

    [Fact]
    public async Task Excluded_category_shows_its_net_amount_even_when_movements_net_to_zero()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var savings = Acct("1010", "Fake Savings", AccountType.Asset, kind: AccountKind.Bank);
        var drawsA = Acct("3200", "Fake Owner Draws", AccountType.Equity, kind: AccountKind.OwnerDraws);
        var drawsB = Acct("3210", "Fake Owner Draws Reversal", AccountType.Equity, kind: AccountKind.OwnerDraws);
        var store = StoreWith(period, new[] { checking, savings, drawsA, drawsB });

        await Post(store, period, (checking, 200m), (savings, -200m));   // transfer between own accounts
        await Post(store, period, (drawsA, 200m), (savings, -200m));     // owner draw
        await Post(store, period, (savings, 200m), (drawsB, -200m));     // draw reversed

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        // Each bucket had movement but nets to zero, so it shows the net 0.00 rather than "none found".
        Assert.Equal("0.00", Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == "Money in your bank accounts - not income or expense")[4]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == "Money you took out - not on Schedule C")[4]);
        // Buckets with no movement at all still say "none found".
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Money you put in - not on Schedule C" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Equipment and other asset purchases - goes to depreciation, preparer to handle" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Loan money received" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Loan principal" && r[4] == "none found");
        Assert.Contains(rows, r => r[6] == "Excluded on purpose" && r[3] == "Not sure what this is - not on Schedule C" && r[4] == "none found");
    }

    [Fact]
    public async Task An_expense_on_SCHC_NONE_is_taken_out_in_the_tie_out_and_listed()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var oddExpense = Acct("5900", "Fake Odd Expense", AccountType.Expense, "SCHC-NONE");
        var store = StoreWith(period, new[] { checking, sales, oddExpense });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (oddExpense, 100m), (checking, -100m));
        period.Lock(Now); // BG-154: readiness needs the year locked.

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        // The take-out step sits immediately after the unmapped add-back step, add-back sign convention.
        var unmappedStep = rows.FindIndex(r => r[3] == "Add back items not on a Schedule C line yet (unmapped accounts)");
        Assert.True(unmappedStep >= 0, "the unmapped add-back step is present");
        Assert.Equal("Take out items not on Schedule C (not deductible)", rows[unmappedStep + 1][3]);
        Assert.Equal("100.00", rows[unmappedStep + 1][4]);
        // The account itself is listed immediately under the step.
        var listed = Assert.Single(rows, r => r[0] == "5900" && r[6] == "Tie-out");
        Assert.Equal("SCHC-NONE", listed[2]);
        Assert.Equal("100.00", listed[4]);
        Assert.Equal(unmappedStep + 2, rows.FindIndex(r => r[0] == "5900" && r[6] == "Tie-out"));
        // The form path never saw the expense, and the tie-out still agrees to the penny.
        Assert.Equal("500.00", Assert.Single(rows, r => r[2] == "SCHC-29")[5]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
        // SCHC-NONE counts as resolved, so the book is ready.
        Assert.Equal("Ready for your CPA", Assert.Single(rows, r => r[6] == "Status")[1]);
    }

    [Fact]
    public async Task An_income_on_SCHC_NONE_is_taken_out_in_the_tie_out_and_listed()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var oddIncome = Acct("4950", "Fake Odd Income", AccountType.Revenue, "SCHC-NONE");
        var store = StoreWith(period, new[] { checking, sales, oddIncome });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (checking, 100m), (oddIncome, -100m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        var unmappedStep = rows.FindIndex(r => r[3] == "Add back items not on a Schedule C line yet (unmapped accounts)");
        Assert.True(unmappedStep >= 0, "the unmapped add-back step is present");
        Assert.Equal("Take out items not on Schedule C (not deductible)", rows[unmappedStep + 1][3]);
        // noneExpenses - noneIncome = 0 - 100, same sign convention as the other add-back steps.
        Assert.Equal("-100.00", rows[unmappedStep + 1][4]);
        var listed = Assert.Single(rows, r => r[0] == "4950" && r[6] == "Tie-out");
        Assert.Equal("SCHC-NONE", listed[2]);
        Assert.Equal("100.00", listed[4]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
    }

    [Fact]
    public async Task A_balance_sheet_account_with_no_kind_lands_on_the_not_sure_row()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var mystery = Acct("3999", "Fake Mystery Account", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var store = StoreWith(period, new[] { checking, mystery, sales });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (mystery, 75m), (checking, -75m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        Assert.Equal("75.00", Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == "Not sure what this is - not on Schedule C")[4]);
        // The bank row carries only the checking movement.
        Assert.Equal("425.00", Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == "Money in your bank accounts - not income or expense")[4]);
        Assert.Equal("none found", Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == "Equipment and other asset purchases - goes to depreciation, preparer to handle")[4]);
    }

    [Fact]
    public async Task A_fixed_asset_credit_movement_shows_as_sold_or_retired_not_equipment()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var equipment = Acct("1500", "Fake Equipment", AccountType.Asset, kind: AccountKind.FixedAsset);
        var oldMachine = Acct("1520", "Fake Old Machine", AccountType.Asset, kind: AccountKind.FixedAsset);
        var store = StoreWith(period, new[] { checking, equipment, oldMachine });

        await Post(store, period, (equipment, 150m), (checking, -150m)); // purchase, debit movement
        await Post(store, period, (checking, 90m), (oldMachine, -90m));  // disposal, credit movement

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        Assert.Equal("150.00", Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == "Equipment and other asset purchases - goes to depreciation, preparer to handle")[4]);
        Assert.Equal("90.00", Assert.Single(rows, r => r[6] == "Excluded on purpose" && r[3] == "Fixed assets sold or retired - preparer to handle")[4]);
    }

    [Fact]
    public async Task Computed_lines_3_5_and_7_follow_the_form_math_with_other_income()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var returns = Acct("4900", "Fake Returns", AccountType.Revenue, "SCHC-2");
        var cogs = Acct("5000", "Fake COGS", AccountType.Expense, "SCHC-COGS");
        var otherIncome = Acct("4100", "Fake Other Income", AccountType.Revenue, "SCHC-6");
        var store = StoreWith(period, new[] { checking, sales, returns, cogs, otherIncome });

        await Post(store, period, (checking, 1000m), (sales, -1000m));
        await Post(store, period, (returns, 50m), (checking, -50m));
        await Post(store, period, (cogs, 200m), (checking, -200m));
        await Post(store, period, (checking, 75m), (otherIncome, -75m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        int IndexOf(Func<IReadOnlyList<string>, bool> pick) => rows.FindIndex(r => pick(r));

        // Line 6 renders its own account rows and subtotal inside Part I, in form order.
        var otherRow = IndexOf(r => r[0] == "4100");
        var otherSubtotal = IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-6");
        Assert.True(otherRow >= 0 && otherSubtotal == otherRow + 1, "the line 6 account row is followed by its subtotal");
        Assert.Equal("Part I", rows[otherRow][6]);
        Assert.Equal("75.00", rows[otherSubtotal][5]);
        Assert.Equal(DefaultLabels["SCHC-6"], rows[otherRow][3]);

        // Line 3 = line 1 - line 2 = 1000 - 50; line 5 = line 3 - line 4 = 950 - 200;
        // line 7 = line 5 + line 6 = 750 + 75.
        var line3 = Assert.Single(rows, r => r[2] == "SCHC-3");
        Assert.Equal("Line 3: Subtract line 2 from line 1", line3[3]);
        Assert.Equal("950.00", line3[4]);
        Assert.Equal("950.00", line3[5]);
        var line5 = Assert.Single(rows, r => r[2] == "SCHC-5");
        Assert.Equal("Line 5: Gross profit. Subtract line 4 from line 3", line5[3]);
        Assert.Equal("750.00", line5[4]);
        Assert.Equal("750.00", line5[5]);
        var line7 = Assert.Single(rows, r => r[2] == "SCHC-7");
        Assert.Equal("Line 7: Gross income. Add lines 5 and 6", line7[3]);
        Assert.Equal("825.00", line7[4]);
        Assert.Equal("825.00", line7[5]);

        // Form order: 3 after the line 2 subtotal, 5 after the line 4 subtotal, 7 after line 6.
        Assert.True(IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-2") < IndexOf(r => r[2] == "SCHC-3"));
        Assert.True(IndexOf(r => r[2] == "SCHC-3") < IndexOf(r => r[0] == "5000"));
        Assert.True(IndexOf(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS") < IndexOf(r => r[2] == "SCHC-5"));
        Assert.True(IndexOf(r => r[2] == "SCHC-5") < otherRow);
        Assert.True(otherSubtotal < IndexOf(r => r[2] == "SCHC-7"));

        // Line 28 = 0 here, line 29 = 825; the tie-out still agrees to the penny.
        Assert.Equal("0.00", Assert.Single(rows, r => r[2] == "SCHC-28")[5]);
        Assert.Equal("825.00", Assert.Single(rows, r => r[2] == "SCHC-29")[5]);
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
        Assert.Equal("Line 29: $825.00", Assert.Single(rows, r => r[6] == "Headline")[3]);
        Assert.Contains(rows, r => r[6] == "Tie-out" && r[3] == "Your books show $825.00 profit; the form shows $825.00.");
    }

    [Fact]
    public async Task Note_rows_sit_under_their_lines_with_the_council_wording()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var cogs = Acct("5000", "Fake COGS", AccountType.Expense, "SCHC-COGS");
        var car = Acct("5200", "Fake Car and Truck", AccountType.Expense, "SCHC-9");
        var depreciation = Acct("5400", "Fake Depreciation", AccountType.Expense, "SCHC-13");
        var meals = Acct("6000", "Fake Meals", AccountType.Expense, "SCHC-24B", isMeals: true);
        var wages = Acct("6410", "Fake Wages", AccountType.Expense, "SCHC-26");
        var energy = Acct("6420", "Fake Energy Deduction", AccountType.Expense, "SCHC-27A");
        var store = StoreWith(period, new[] { checking, sales, cogs, car, depreciation, meals, wages, energy });

        await Post(store, period, (checking, 1000m), (sales, -1000m));
        await Post(store, period, (cogs, 200m), (checking, -200m));
        await Post(store, period, (car, 30m), (checking, -30m));
        await Post(store, period, (depreciation, 60m), (checking, -60m));
        await Post(store, period, (meals, 80m), (checking, -80m));
        await Post(store, period, (wages, 500m), (checking, -500m));
        await Post(store, period, (energy, 25m), (checking, -25m));

        var order = new[] { "SCHC-1", "SCHC-2", "SCHC-COGS", "SCHC-6", "SCHC-9", "SCHC-13", "SCHC-24B", "SCHC-26", "SCHC-27A", "SCHC-NONE" };
        var labels = new Dictionary<string, string>
        {
            ["SCHC-1"] = "Line 1: Gross receipts or sales",
            ["SCHC-2"] = "Line 2: Returns and allowances",
            ["SCHC-COGS"] = "Line 4: Cost of goods sold",
            ["SCHC-6"] = "Line 6: Other income, including federal and state gasoline or fuel tax credit or refund",
            ["SCHC-9"] = "Line 9: Car and truck expenses",
            ["SCHC-13"] = "Line 13: Depreciation and section 179 expense deduction (not included in Part III)",
            ["SCHC-24B"] = "Line 24b: Deductible meals",
            ["SCHC-26"] = "Line 26: Wages (less employment credits)",
            ["SCHC-27A"] = "Line 27a: Energy efficient commercial buildings deduction (attach Form 7205)",
            ["SCHC-NONE"] = "Not on a Schedule C line",
        };
        var report = await UseCase(store, new SolePropTaxMaps(order, labels))
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        void NoteUnder(string lineId, string text)
        {
            var subtotal = rows.FindIndex(r => r[1] == "Subtotal" && r[2] == lineId);
            Assert.True(subtotal >= 0, $"line {lineId} has a subtotal");
            Assert.Equal(text, rows[subtotal + 1][1]);
            Assert.Equal("Note", rows[subtotal + 1][6]);
        }

        NoteUnder("SCHC-1", "Compare with the 1099-NEC and 1099-K forms you received.");
        NoteUnder("SCHC-COGS", "Line 4 equals line 42. If you keep inventory, fill in Part III below; until then this is what you posted.");
        NoteUnder("SCHC-9", "Needs Part IV or Form 4562; your preparer completes it.");
        NoteUnder("SCHC-13", "Book depreciation from your books; your preparer figures tax depreciation on Form 4562.");
        NoteUnder("SCHC-24B", "Usually 50%; 80% for DOT hours-of-service workers; preparer confirms.");
        NoteUnder("SCHC-26", "Don't include pay to yourself.");
        NoteUnder("SCHC-27A", "Needs Form 7205.");
    }

    private static readonly string[] PayrollOrder = { "SCHC-1", "SCHC-23", "SCHC-26", "SCHC-NONE" };

    private static readonly Dictionary<string, string> PayrollLabels = new()
    {
        ["SCHC-1"] = "Line 1: Gross receipts or sales",
        ["SCHC-23"] = "Line 23: Taxes and licenses",
        ["SCHC-26"] = "Line 26: Wages (less employment credits)",
        ["SCHC-NONE"] = "Not on a Schedule C line",
    };

    [Fact]
    public async Task Payroll_warning_appears_when_line_26_has_wages_and_line_23_is_empty()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var wages = Acct("6410", "Fake Wages", AccountType.Expense, "SCHC-26");
        var store = StoreWith(period, new[] { checking, wages });
        await Post(store, period, (wages, 500m), (checking, -500m));

        var report = await UseCase(store, new SolePropTaxMaps(PayrollOrder, PayrollLabels))
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows.ToList();

        // The warning sits directly under the line 26 note.
        var note = rows.FindIndex(r => r[1] == "Don't include pay to yourself.");
        Assert.True(note >= 0, "the line 26 note is present");
        Assert.Equal("Warning", rows[note + 1][6]);
        Assert.Equal("Employer payroll taxes usually go on line 23; check with your CPA.", rows[note + 1][1]);
        Assert.Single(rows, r => r[6] == "Warning");
    }

    [Fact]
    public async Task Payroll_warning_is_absent_when_line_23_has_activity()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var wages = Acct("6410", "Fake Wages", AccountType.Expense, "SCHC-26");
        var taxes = Acct("6400", "Fake Taxes and Licenses", AccountType.Expense, "SCHC-23");
        var store = StoreWith(period, new[] { checking, wages, taxes });
        await Post(store, period, (wages, 500m), (checking, -500m));
        await Post(store, period, (taxes, 50m), (checking, -50m));

        var report = await UseCase(store, new SolePropTaxMaps(PayrollOrder, PayrollLabels))
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        Assert.Contains(rows, r => r[1] == "Don't include pay to yourself.");
        Assert.DoesNotContain(rows, r => r[6] == "Warning");
    }

    [Fact]
    public async Task Payroll_warning_is_absent_when_line_26_is_zero()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var wages = Acct("6410", "Fake Wages", AccountType.Expense, "SCHC-26");
        var store = StoreWith(period, new[] { checking, sales, wages });
        await Post(store, period, (checking, 100m), (sales, -100m));

        var report = await UseCase(store, new SolePropTaxMaps(PayrollOrder, PayrollLabels))
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        Assert.DoesNotContain(rows, r => r[6] == "Warning");
        Assert.DoesNotContain(rows, r => r[1] == "Don't include pay to yourself.");
    }

    [Fact]
    public async Task Tie_out_sentence_reads_loss_when_the_books_show_a_loss()
    {
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset);
        var supplies = Acct("5800", "Fake Supplies", AccountType.Expense, "SCHC-22");
        var store = StoreWith(period, new[] { checking, supplies });
        await Post(store, period, (supplies, 100m), (checking, -100m));

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        var rows = report.Report.Rows;

        // A negative book net reads as a loss at its absolute value; both zero clauses drop out.
        Assert.Contains(rows, r => r[6] == "Tie-out" && r[3] == "Your books show $100.00 loss; the form shows $-100.00.");
        Assert.Equal("0.00", Assert.Single(rows, r => r[3] == "Difference")[4]);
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
            Assert.Equal(new[] { "Date", "Posted at", "Entry", "Memo", "Account", "Account name", "Debit", "Credit", "Reference", "Status", "Reverses" },
                response.GetProperty("columns").EnumerateArray().Select(c => c.GetString()).ToArray());
            // Only the supplies account's own ledger line comes back, not the meals or checking legs.
            var row = Assert.Single(response.GetProperty("rows").EnumerateArray());
            Assert.Equal("2026-03-05", row[0].GetString());
            Assert.Equal("5800", row[4].GetString());
            Assert.Equal("100.00", row[6].GetString());
            Assert.Equal("0.00", row[7].GetString());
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
            Assert.Equal("6000", row[4].GetString());
            Assert.Equal("80.00", row[6].GetString());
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
            // BG-154: readiness needs the year locked; balanced books and an empty inbox close cleanly.
            await host.PostAsync($"/api/ledger/years/{Year}/close", new { });

            // BG-149: the export route writes the file to disk and returns { savedTo, fileName }.
            var export = await host.GetAsync($"/api/reports/schedule-c-map?year={Year}&format=csv");
            var savedTo = export.GetProperty("savedTo").GetString();
            Assert.True(File.Exists(savedTo), $"Export file not on disk: {savedTo}");
            var csv = await File.ReadAllTextAsync(savedTo);
            Assert.Contains("Section", csv);
            Assert.Contains("Subtotal", csv);
            Assert.Contains("Ready for your CPA", csv);
            Assert.Contains("Books P&L net income for the same period", csv);
            Assert.Contains("Difference", csv);
            // The SC1b rows ride along in the same export: headline, basis label, tie-out
            // sentence and the records footer.
            Assert.Contains("Headline", csv);
            Assert.Contains("Line 29: $-100.00", csv);
            Assert.Contains("Basis as recorded; your preparer confirms line F.", csv);
            Assert.Contains("Your books show $100.00 loss; the form shows $-100.00.", csv);
            Assert.Contains("Keep receipts, invoices, deposit slips and canceled checks, generally for 3 years (IRS Pub 583). Keep employment tax records for at least 4 years after filing the 4th quarter for the year (IRS employment tax recordkeeping).", csv);
            // OWASP CSV injection: a cell starting with = gets the leading single-quote prefix.
            Assert.Contains("'=Fake Business", csv);
            // No cell that a spreadsheet would read as a formula survives unneutralized; plain
            // numbers such as -100.00 stay numeric by design.
            foreach (var line in csv.Split('\n'))
            {
                foreach (var cell in line.Split(','))
                {
                    var trimmed = cell.Trim().Trim('"');
                    if (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@'
                        && !decimal.TryParse(trimmed, System.Globalization.NumberStyles.Number,
                            System.Globalization.CultureInfo.InvariantCulture, out _))
                    {
                        Assert.StartsWith("'", trimmed);
                    }
                }
            }
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Cash_basis_with_an_unpaid_bill_warns_on_schedule_c_and_pnl_and_stays_a_draft()
    {
        // BG-153: fresh books plus one unpaid bill. The warning comes from the backend report,
        // not from the browser, and the readiness row says Draft while it applies.
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var supplies = Acct("5800", "Fake Supplies", AccountType.Expense, "SCHC-22");
        var payable = Acct("2000", "Fake Accounts Payable", AccountType.Liability, kind: AccountKind.Payable);
        var receivable = Acct("1100", "Fake Accounts Receivable", AccountType.Asset, kind: AccountKind.Receivable);
        var store = StoreWith(period, new[] { checking, sales, supplies, payable, receivable });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (supplies, 70m), (payable, -70m));    // bill received, not yet paid
        await Post(store, period, (receivable, 120m), (checking, -120m)); // customer still owes us
        period.Lock(Now);

        const string CashWarning = "Cash basis: you have unpaid bills or money customers still owe recorded (Accounts Payable / Accounts Receivable). These numbers include them; on cash basis they count only when paid. Your preparer can adjust.";
        var scheduleC = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.Contains(CashWarning, scheduleC.Warnings);
        Assert.Equal("Draft", Assert.Single(scheduleC.Report.Rows, r => r[6] == "Status")[1]);

        var pnl = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, Year));
        Assert.Contains(CashWarning, pnl.Warnings);

        // Accrual basis: the same books carry no warning and read ready.
        var accrual = await UseCase(store, settings: new SolePropSettings("accrual"))
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.DoesNotContain(accrual.Warnings, w => w.Contains("Cash basis"));
        Assert.DoesNotContain(CashWarning, accrual.Warnings);
        Assert.Equal("Ready for your CPA", Assert.Single(accrual.Report.Rows, r => r[6] == "Status")[1]);

        // Both settled (a second set of books, posted before the lock): the balances return to
        // zero and the warning clears.
        var settledPeriod = YearPeriod();
        var settledStore = StoreWith(settledPeriod, new[] { checking, sales, supplies, payable, receivable });
        await Post(settledStore, settledPeriod, (checking, 500m), (sales, -500m));
        await Post(settledStore, settledPeriod, (supplies, 70m), (payable, -70m));
        await Post(settledStore, settledPeriod, (receivable, 120m), (checking, -120m));
        await Post(settledStore, settledPeriod, (payable, 70m), (checking, -70m));
        await Post(settledStore, settledPeriod, (checking, 120m), (receivable, -120m));
        settledPeriod.Lock(Now);
        var settled = await UseCase(settledStore).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.DoesNotContain(settled.Warnings, w => w.Contains("Cash basis"));
        Assert.Equal("Ready for your CPA", Assert.Single(settled.Report.Rows, r => r[6] == "Status")[1]);
    }

    [Fact]
    public async Task A_payroll_tax_payable_balance_does_not_trigger_the_cash_basis_warning()
    {
        // BG-153 follow-up: the warning counts AccountKind.Payable and Receivable only. A payroll
        // liability is not a bill to a vendor, so even a name ending in "Payable" must not fire it.
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var payroll = Acct("2230", "Fake Payroll Tax Payable", AccountType.Liability, kind: AccountKind.PayrollLiability);
        var store = StoreWith(period, new[] { checking, sales, payroll });

        await Post(store, period, (checking, 500m), (sales, -500m));
        await Post(store, period, (checking, 50m), (payroll, -50m)); // payroll tax withheld, not yet paid
        period.Lock(Now);

        var report = await UseCase(store).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.DoesNotContain(report.Warnings, w => w.Contains("Cash basis"));
        Assert.Equal("Ready for your CPA", Assert.Single(report.Report.Rows, r => r[6] == "Status")[1]);
    }

    [Fact]
    public async Task Readiness_needs_the_year_locked_and_no_unimported_papers()
    {
        // BG-154: mapped books on accrual basis still read Not ready while the year is open,
        // and while an unimported paper sits in the inbox.
        var period = YearPeriod();
        var checking = Acct("1000", "Fake Checking", AccountType.Asset, kind: AccountKind.Bank);
        var sales = Acct("4000", "Fake Sales", AccountType.Revenue, "SCHC-1");
        var store = StoreWith(period, new[] { checking, sales });
        await Post(store, period, (checking, 500m), (sales, -500m));
        var accrual = new SolePropSettings("accrual");

        var unlocked = await UseCase(store, settings: accrual).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.Equal("Not ready for your CPA", Assert.Single(unlocked.Report.Rows, r => r[6] == "Status")[1]);

        period.Lock(Now);
        var locked = await UseCase(store, settings: accrual).HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.Equal("Ready for your CPA", Assert.Single(locked.Report.Rows, r => r[6] == "Status")[1]);

        var papers = new FakePaperStore();
        papers.Papers.Add(new PaperRecord
        {
            Id = Guid.NewGuid(), FileName = "fake-statement.csv", Format = PaperFormat.Csv,
            Status = "Needs you", ReadyStage = PaperStageState.NeedsYou, CreatedUtc = Now,
        });
        var withPaper = await UseCase(store, settings: accrual, papers: papers)
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.Equal("Not ready for your CPA", Assert.Single(withPaper.Report.Rows, r => r[6] == "Status")[1]);
        Assert.Contains(withPaper.Report.Rows, r => r[6] == "Warning" && r[1].Contains("not imported"));

        // The paper was added from the inbox: ready again.
        papers.Papers[0].ReadyStage = PaperStageState.Done;
        papers.Papers[0].Status = "Ready";
        var imported = await UseCase(store, settings: accrual, papers: papers)
            .HandleAsync(new ReportQuery(ReportKind.ScheduleCMap, Year));
        Assert.Equal("Ready for your CPA", Assert.Single(imported.Report.Rows, r => r[6] == "Status")[1]);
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
        Application.Interfaces.IBookSettingsStore? settings = null, FakePaperStore? papers = null)
    {
        var taxMaps = maps ?? new SolePropTaxMaps();
        return new BuildReport(store, new FakeImportStore(), settings ?? new SolePropSettings(), taxMaps, new MaskingPiiMasker(),
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Application.Vendors.Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), taxMaps),
            papers ?? new FakePaperStore());
    }

    private sealed class SCorpSettings : Application.Interfaces.IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken ct = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = Year });
    }

    private sealed class SolePropSettings : Application.Interfaces.IBookSettingsStore
    {
        private readonly string _basis;

        public SolePropSettings(string basis = "cash") => _basis = basis;

        public Task<BookSettings?> GetAsync(CancellationToken ct = default)
            => Task.FromResult<BookSettings?>(new BookSettings
            {
                Chart = "sole-proprietor",
                TaxYear = Year,
                BusinessName = "Fake Business",
                AccountingBasis = _basis,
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
