using System.Globalization;
using System.Net;
using System.Text.Json;
using Application.Charts;
using Application.Interfaces;
using Application.Reports;
using Application.Vendors;
using Backend.Endpoints;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Papers.Templates;
using Infrastructure.Reporting;
using Infrastructure.Vendors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Sqlite;
using TrueBalance.Tests.Vendors;

namespace TrueBalance.Tests.Reports;

public class ReportRangeTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(2024, 2, "2024-02-29")]
    [InlineData(2025, 2, "2025-02-28")]
    [InlineData(2024, 1, "2024-01-31")]
    [InlineData(2024, 4, "2024-04-30")]
    [InlineData(2024, 12, "2024-12-31")]
    public void Month_range_covers_the_calendar_month_including_a_leap_day(int year, int month, string end)
    {
        var range = ReportRange.ForMonth(year, month);
        Assert.Equal(new DateOnly(year, month, 1), range.From);
        Assert.Equal(DateOnly.Parse(end, CultureInfo.InvariantCulture), range.To);
    }

    [Theory]
    [InlineData(1, "2024-01-01", "2024-03-31")]
    [InlineData(2, "2024-04-01", "2024-06-30")]
    [InlineData(3, "2024-07-01", "2024-09-30")]
    [InlineData(4, "2024-10-01", "2024-12-31")]
    public void Quarter_range_is_three_calendar_months(int quarter, string start, string end)
    {
        var range = ReportRange.ForQuarter(2024, quarter);
        Assert.Equal(DateOnly.Parse(start, CultureInfo.InvariantCulture), range.From);
        Assert.Equal(DateOnly.Parse(end, CultureInfo.InvariantCulture), range.To);
    }

    [Fact]
    public void Year_and_custom_ranges_keep_their_bounds_and_reject_a_backwards_range()
    {
        var year = ReportRange.ForYear(2026);
        Assert.Equal(new DateOnly(2026, 1, 1), year.From);
        Assert.Equal(new DateOnly(2026, 12, 31), year.To);

        var custom = ReportRange.Custom(new DateOnly(2024, 2, 28), new DateOnly(2024, 2, 29));
        Assert.Equal(new DateOnly(2024, 2, 28), custom.From);
        Assert.Equal(new DateOnly(2024, 2, 29), custom.To);

        var query = new ReportQuery(ReportKind.TrialBalance, 2026);
        Assert.True(query.IsCalendarYear);
        Assert.Equal(year, query.Range);
        Assert.Throws<ArgumentException>(() => _ = new ReportQuery(ReportKind.TrialBalance, 2026, new DateOnly(2026, 1, 1), null).Range);
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportRange.ForMonth(2024, 13));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportRange.ForQuarter(2024, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportRange.Custom(new DateOnly(2024, 3, 2), new DateOnly(2024, 3, 1)));
    }

    [Fact]
    public async Task A_year_call_still_works_and_month_quarter_and_custom_ranges_narrow_it()
    {
        var period = Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var checking = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var expense = new Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense };
        var store = new InMemoryLedgerStore();
        store.AddAccount(checking);
        store.AddAccount(expense);
        store.AddPeriod(period);
        await PostAsync(store, period, new DateOnly(2026, 2, 10), (expense, 40m), (checking, -40m));
        await PostAsync(store, period, new DateOnly(2026, 6, 15), (expense, 100m), (checking, -100m));

        await using var app = await HostAsync(store);
        var client = app.GetTestClient();

        // BG-149: exports return { savedTo, fileName } JSON; the file is on disk.
        var (yearName, yearCsv) = await ReadExportAsync(client, "/api/reports/profit-and-loss?year=2026&format=csv");
        Assert.StartsWith("profit-and-loss-2026", yearName);
        Assert.Contains("Total expenses,140.00", yearCsv, StringComparison.Ordinal);

        var (omittedName, _) = await ReadExportAsync(client, "/api/reports/profit-and-loss?format=csv");
        Assert.StartsWith("profit-and-loss-2026", omittedName);

        var (febName, februaryCsv) = await ReadExportAsync(client, "/api/reports/profit-and-loss?year=2026&month=2&format=csv");
        Assert.StartsWith("profit-and-loss-2026-02", febName);
        Assert.Contains("Total expenses,40.00", februaryCsv, StringComparison.Ordinal);
        Assert.DoesNotContain("100.00", februaryCsv, StringComparison.Ordinal);

        var (qName, quarterCsv) = await ReadExportAsync(client, "/api/reports/profit-and-loss?year=2026&quarter=1&format=csv");
        Assert.StartsWith("profit-and-loss-2026-Q1", qName);
        Assert.Contains("Total expenses,40.00", quarterCsv, StringComparison.Ordinal);

        var (customName, customCsv) = await ReadExportAsync(client, "/api/reports/profit-and-loss?from=2026-06-01&to=2026-06-30&format=csv");
        Assert.StartsWith("profit-and-loss-2026-06-01-to-2026-06-30", customName);
        Assert.Contains("Total expenses,100.00", customCsv, StringComparison.Ordinal);
        Assert.DoesNotContain("40.00", customCsv, StringComparison.Ordinal);

        var json = await client.GetAsync("/api/reports/profit-and-loss?year=2026&format=json");
        Assert.Equal(HttpStatusCode.OK, json.StatusCode);
        Assert.Equal("application/json", json.Content.Headers.ContentType?.MediaType);
        var jsonBody = await json.Content.ReadAsStringAsync();
        Assert.Contains("\"columns\"", jsonBody, StringComparison.Ordinal);
        Assert.Contains("Total expenses", jsonBody, StringComparison.Ordinal);
        Assert.Contains("140.00", jsonBody, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/profit-and-loss?year=2026&month=13")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/profit-and-loss?year=2026&quarter=5")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/profit-and-loss?year=2026&month=1&quarter=1")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/profit-and-loss?from=2026-03-02&to=2026-03-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/profit-and-loss?from=2026-03-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/profit-and-loss?from=2026-03-01&to=2026-03-31&month=3")).StatusCode);
    }

    [Fact]
    public async Task Each_report_total_on_the_real_store_follows_the_range_and_year_two_opens_with_year_one()
    {
        using var books = new Books();
        await books.Run(async db =>
        {
            var y1 = Period.Create("Fake Period 2025", new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));
            var y2 = Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            var checking = Account("1000", "Fake Checking", AccountType.Asset);
            var payable = Account("2000", "Fake Payable", AccountType.Liability);
            var equity = Account("3000", "Fake Equity", AccountType.Equity);
            var retained = Account("3100", "Retained Earnings", AccountType.Equity);
            var revenue = Account("4000", "Fake Revenue", AccountType.Revenue);
            var expense = Account("5000", "Fake Expense", AccountType.Expense, "1120S-20");
            db.AddRange(y1, y2, checking, payable, equity, retained, revenue, expense);
            db.BookSettings.Add(new BookSettings { Id = BookSettings.SingleId, Chart = "s-corporation", TaxYear = 2026 });
            await db.SaveChangesAsync();

            var ledger = new EfLedgerStore(db);
            await PostAsync(ledger, y1, new DateOnly(2025, 6, 15), (expense, 100m), (checking, -100m));
            await PostAsync(ledger, y1, new DateOnly(2025, 6, 15), (checking, 500m), (revenue, -500m));
            await PostAsync(ledger, y1, new DateOnly(2025, 6, 15), (checking, 200m), (payable, -200m));
            await PostAsync(ledger, y1, new DateOnly(2025, 6, 15), (payable, 50m), (checking, -50m));
            var januaryPay = await PostAsync(ledger, y2, new DateOnly(2026, 1, 15), (expense, 10m), (checking, -10m));
            await PostAsync(ledger, y2, new DateOnly(2026, 2, 10), (expense, 40m), (checking, -40m));
            await PostAsync(ledger, y2, new DateOnly(2026, 3, 5), (checking, 80m), (revenue, -80m));
            var marchPay = await PostAsync(ledger, y2, new DateOnly(2026, 3, 18), (expense, 30m), (checking, -30m));

            var vendor = new Vendor { Id = Guid.NewGuid(), Name = "Fake Vendor 1", Issue1099 = true, TaxIdKind = "ein", TaxIdLastFour = "4821" };
            var vendors = new EfVendorStore(db);
            await vendors.AddAsync(vendor);
            await vendors.SaveAsync();
            var payments = new EfVendorPaymentStore(db);
            await payments.AddAsync(VendorPayment.Create(vendor.Id, januaryPay, PaidBy.BankOrCash, Now));
            await payments.AddAsync(VendorPayment.Create(vendor.Id, marchPay, PaidBy.BankOrCash, Now));
            await payments.SaveAsync();

            await new EfMileageLogStore(db).AddAsync(MileageLogEntry.Record(
                new DateOnly(2026, 1, 8), "Fake errand", 4.0m, 0m, 0m, "Fake Place", "Fake Home", "Fake Car", null, false));
            await new EfMileageLogStore(db).AddAsync(MileageLogEntry.Record(
                new DateOnly(2026, 3, 12), "Fake errand", 11.5m, 4.0m, 15.5m, "Fake Place", "Fake Home", "Fake Car", null, false));
            await new EfExpenseStore(db).AddAsync(ExpenseRecord.Stage(
                new DateOnly(2026, 1, 9), "Fake Shop", 7.00m, "Fake supplies", PaidWith.Cash, true, null, Now));
            await new EfExpenseStore(db).AddAsync(ExpenseRecord.Stage(
                new DateOnly(2026, 3, 12), "Fake Shop", 9.50m, "Fake supplies", PaidWith.Cash, true, null, Now));

            var marchBatch = ImportBatch.Queue(Guid.NewGuid(), ".csv", new DateTime(2026, 3, 12, 15, 0, 0, DateTimeKind.Utc));
            marchBatch.MarkStaged();
            var januaryBatch = ImportBatch.Queue(Guid.NewGuid(), ".csv", new DateTime(2026, 1, 9, 15, 0, 0, DateTimeKind.Utc));
            januaryBatch.MarkStaged();
            db.ImportBatches.AddRange(marchBatch, januaryBatch);
            db.StagedRows.Add(StagedRow.Stage(marchBatch, checking.Id, 1, new DateOnly(2026, 3, 12), "Fake row", 9.50m, null, false));
            await db.SaveChangesAsync();

            var maps = new RangeTaxMaps();
            var build = new BuildReport(ledger, new EfImportStore(db), new EfBookSettingsStore(db), maps, new MaskingPiiMasker(),
                new EfMileageLogStore(db), new EfExpenseStore(db), new Get1099Summary(vendors, ledger, payments, maps), new EfPaperStore(db));

            var firstYear = (await build.HandleAsync(new ReportQuery(ReportKind.BalanceSheet, 2025))).Report;
            var secondYear = (await build.HandleAsync(new ReportQuery(ReportKind.BalanceSheet, 2026))).Report;
            Assert.Equal("550.00", Cell(firstYear, "Total assets"));
            Assert.Equal("0.00", Opening(firstYear, "Total assets"));
            Assert.Equal("150.00", Cell(firstYear, "Total liabilities"));
            Assert.Equal("400.00", Cell(firstYear, "Net income (current year)"));
            Assert.Equal("400.00", Cell(firstYear, "Total equity"));
            Assert.Equal(Cell(firstYear, "Total assets"), Cell(firstYear, "Total liabilities and equity"));
            Assert.Equal(Cell(firstYear, "Total assets"), Opening(secondYear, "Total assets"));
            Assert.Equal(Cell(firstYear, "Total liabilities"), Opening(secondYear, "Total liabilities"));
            Assert.Equal("400.00", Opening(secondYear, "Retained Earnings"));
            Assert.Equal("0.00", Opening(secondYear, "Net income (current year)"));
            Assert.Equal("400.00", Opening(secondYear, "Total equity"));
            Assert.Equal(Opening(secondYear, "Total assets"), Opening(secondYear, "Total liabilities and equity"));
            Assert.Equal(Cell(secondYear, "Total assets"), Cell(secondYear, "Total liabilities and equity"));
            Assert.DoesNotContain(secondYear.Rows, r => r[2] == "Fake Equity");

            var trial = (await build.HandleAsync(new ReportQuery(ReportKind.TrialBalance, 2026))).Report;
            var trialTotal = Named(trial, 1, "Total");
            Assert.Equal("630.00", trialTotal[3]);
            Assert.Equal(trialTotal[3], trialTotal[4]);
            Assert.Equal("0.00", trialTotal[5]);
            Assert.Equal("550.00", Named(trial, 1, "Fake Checking")[5]);
            Assert.Equal("-400.00", Named(trial, 1, "Retained Earnings")[5]);

            var march = new ReportQuery(ReportKind.ProfitAndLoss, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
            var marchPl = (await build.HandleAsync(march)).Report;
            Assert.Equal("80.00", Cell(marchPl, "Total revenue"));
            Assert.Equal("30.00", Cell(marchPl, "Total expenses"));
            Assert.Equal("50.00", Cell(marchPl, "Net income"));
            var februaryPl = (await build.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, 2026, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)))).Report;
            Assert.Equal("40.00", Cell(februaryPl, "Total expenses"));
            Assert.Equal("-40.00", Cell(februaryPl, "Net income"));
            var yearPl = (await build.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, 2026))).Report;
            Assert.Equal("80.00", Cell(yearPl, "Total revenue"));
            Assert.Equal("80.00", Cell(yearPl, "Total expenses"));
            Assert.Equal("0.00", Cell(yearPl, "Net income"));
            var quarter = ReportRange.ForQuarter(2026, 1);
            var quarterPl = (await build.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, 2026, quarter.From, quarter.To))).Report;
            Assert.Equal("80.00", Cell(quarterPl, "Total expenses"));

            var marchSheet = (await build.HandleAsync(new ReportQuery(ReportKind.BalanceSheet, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))).Report;
            Assert.Equal("500.00", Opening(marchSheet, "Fake Checking"));
            Assert.Equal("-50.00", Opening(marchSheet, "Net income (current year)"));
            Assert.Equal("0.00", Cell(marchSheet, "Net income (current year)"));
            Assert.Equal(Opening(marchSheet, "Total assets"), Opening(marchSheet, "Total liabilities and equity"));

            var ledgerDetail = (await build.HandleAsync(new ReportQuery(ReportKind.GeneralLedger, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))).Report;
            Assert.Equal(4, ledgerDetail.Rows.Count);
            Assert.Equal(110m, ledgerDetail.Rows.Sum(r => decimal.Parse(r[6], CultureInfo.InvariantCulture)));
            Assert.Equal(110m, ledgerDetail.Rows.Sum(r => decimal.Parse(r[7], CultureInfo.InvariantCulture)));

            var tax = (await build.HandleAsync(new ReportQuery(ReportKind.TaxLineSummary, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))).Report;
            Assert.Equal(Cell(marchPl, "Total expenses"), Assert.Single(tax.Rows, r => r[1] == "Total expenses (tax lines only, deductible share)")[2]);

            var miles = (await build.HandleAsync(new ReportQuery(ReportKind.MileageLog, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))).Report;
            Assert.Equal("11.5", Named(miles, 1, "Total business miles")[3]);
            var milesYear = (await build.HandleAsync(new ReportQuery(ReportKind.MileageLog, 2026))).Report;
            Assert.Equal("15.5", Named(milesYear, 1, "Total miles for the year")[3]);

            var expenseList = (await build.HandleAsync(new ReportQuery(ReportKind.ExpenseList, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))).Report;
            Assert.Equal("9.50", expenseList.Rows[^1][3]);
            var expenseYear = (await build.HandleAsync(new ReportQuery(ReportKind.ExpenseList, 2026))).Report;
            Assert.Equal("16.50", expenseYear.Rows[^1][3]);

            var receipts = (await build.HandleAsync(new ReportQuery(ReportKind.ReceiptsIndex, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))).Report;
            Assert.Equal("1", Assert.Single(receipts.Rows)[4]);
            Assert.Equal(2, (await build.HandleAsync(new ReportQuery(ReportKind.ReceiptsIndex, 2026))).Report.Rows.Count);

            var form = (await build.HandleAsync(new ReportQuery(ReportKind.Vendor1099Summary, 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)))).Report;
            Assert.Equal("Paid", form.Columns[2]);
            var marchVendor = Assert.Single(form.Rows);
            Assert.Equal("Fake Vendor 1", marchVendor[0]);
            Assert.Equal("30.00", marchVendor[2]);
            // A month is not a calendar year, so the 1099 status stays blank rather than judging one month against a yearly limit.
            Assert.Equal(string.Empty, marchVendor[4]);
            var januaryForm = (await build.HandleAsync(new ReportQuery(ReportKind.Vendor1099Summary, 2026, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)))).Report;
            Assert.Equal("10.00", Assert.Single(januaryForm.Rows)[2]);
            Assert.Equal(string.Empty, Assert.Single(januaryForm.Rows)[4]);
            var yearForm = (await build.HandleAsync(new ReportQuery(ReportKind.Vendor1099Summary, 2026))).Report;
            Assert.Equal("Paid in 2026", yearForm.Columns[2]);
            Assert.Equal("40.00", Assert.Single(yearForm.Rows)[2]);
            // The calendar year judges the whole year at once, not the month picked on screen.
            Assert.Equal("Needs a 1099", Assert.Single(yearForm.Rows)[4]);
        });
    }

    [Fact]
    public async Task A_leap_day_posting_is_inside_february_and_outside_the_day_before()
    {
        using var books = new Books();
        await books.Run(async db =>
        {
            var period = Period.Create("Fake Period 2024", new DateOnly(2024, 1, 1), new DateOnly(2024, 12, 31));
            var checking = Account("1000", "Fake Checking", AccountType.Asset);
            var expense = Account("5000", "Fake Expense", AccountType.Expense);
            db.AddRange(period, checking, expense);
            db.BookSettings.Add(new BookSettings { Id = BookSettings.SingleId, Chart = "s-corporation", TaxYear = 2024 });
            await db.SaveChangesAsync();
            var ledger = new EfLedgerStore(db);
            await PostAsync(ledger, period, new DateOnly(2024, 2, 29), (expense, 5m), (checking, -5m));
            var build = ReportFor(db, ledger);

            var february = ReportRange.ForMonth(2024, 2);
            var inMonth = (await build.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, 2024, february.From, february.To))).Report;
            Assert.Equal("5.00", Cell(inMonth, "Total expenses"));
            var before = (await build.HandleAsync(new ReportQuery(ReportKind.ProfitAndLoss, 2024, new DateOnly(2024, 2, 1), new DateOnly(2024, 2, 28)))).Report;
            Assert.Equal("0.00", Cell(before, "Total expenses"));
        });
    }

    [Fact]
    public async Task Sole_proprietor_prior_income_opens_on_owner_equity()
    {
        using var books = new Books();
        await books.Run(async db =>
        {
            var sheet = await TwoYearSheet(db, "sole-proprietor", Account("3000", "Owner Equity", AccountType.Equity), 200m);
            Assert.Equal("200.00", Opening(sheet, "Owner Equity"));
            Assert.Equal("200.00", Opening(sheet, "Total equity"));
            Assert.Equal(Opening(sheet, "Total assets"), Opening(sheet, "Total liabilities and equity"));
            Assert.DoesNotContain(sheet.Rows, r => r[2].Contains("Retained", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public async Task Household_prior_income_is_not_rolled_into_opening_balances()
    {
        using var books = new Books();
        await books.Run(async db =>
        {
            var sheet = await TwoYearSheet(db, "household", Account("3000", "Opening Balances", AccountType.Equity), 50m);
            Assert.Equal("50.00", Opening(sheet, "Retained earnings"));
            Assert.DoesNotContain(sheet.Rows, r => r[2] == "Opening Balances");
            Assert.Equal(Opening(sheet, "Total assets"), Opening(sheet, "Total liabilities and equity"));
        });
    }

    private static async Task<ReportData> TwoYearSheet(OfflineCPADbContext db, string chart, Account equity, decimal income)
    {
        var y1 = Period.Create("Fake Period 2025", new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));
        var y2 = Period.Create("Fake Period 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var checking = Account("1000", "Fake Checking", AccountType.Asset);
        var revenue = Account("4000", "Fake Revenue", AccountType.Revenue);
        db.AddRange(y1, y2, checking, equity, revenue);
        db.BookSettings.Add(new BookSettings { Id = BookSettings.SingleId, Chart = chart, TaxYear = 2026 });
        await db.SaveChangesAsync();
        var ledger = new EfLedgerStore(db);
        await PostAsync(ledger, y1, new DateOnly(2025, 6, 15), (checking, income), (revenue, -income));
        return (await ReportFor(db, ledger).HandleAsync(new ReportQuery(ReportKind.BalanceSheet, 2026))).Report;
    }

    private static BuildReport ReportFor(OfflineCPADbContext db, EfLedgerStore ledger)
    {
        var maps = new RangeTaxMaps();
        return new BuildReport(ledger, new EfImportStore(db), new EfBookSettingsStore(db), maps, new MaskingPiiMasker(),
            new EfMileageLogStore(db), new EfExpenseStore(db),
            new Get1099Summary(new EfVendorStore(db), ledger, new EfVendorPaymentStore(db), maps), new EfPaperStore(db));
    }

    private static Account Account(string code, string name, AccountType type, string? taxLineId = null) =>
        new() { Code = code, Name = name, Type = type, TaxLineId = taxLineId };

    private static async Task<Guid> PostAsync(ILedgerStore store, Period period, DateOnly date, params (Account Account, decimal Amount)[] lines)
    {
        var entry = JournalEntry.CreateDraft(date, "Fake Vendor 1 purchase", period,
            lines.Select(l => Posting.Create(l.Account.Id, l.Amount)).ToList(), Now);
        entry.Post(period, Now);
        await store.AddEntryAsync(entry);
        await store.SaveChangesAsync();
        return entry.Id;
    }

    private static string Cell(ReportData report, string name) => Named(report, 2, name)[3];

    private static string Opening(ReportData report, string name) => Named(report, 2, name)[4];

    private static IReadOnlyList<string> Named(ReportData report, int nameColumn, string name) =>
        Assert.Single(report.Rows, r => r[nameColumn] == name);

    /// <summary>
    /// BG-149: the export route writes the file to disk and returns { savedTo, fileName }.
    /// Returns the file name and the file's text content.
    /// </summary>
    private static async Task<(string FileName, string Content)> ReadExportAsync(HttpClient client, string route)
    {
        var response = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var savedTo = doc.RootElement.GetProperty("savedTo").GetString();
        var fileName = doc.RootElement.GetProperty("fileName").GetString() ?? string.Empty;
        Assert.True(File.Exists(savedTo), $"Export file not on disk: {savedTo}");
        return (fileName, await File.ReadAllTextAsync(savedTo));
    }

    private static async Task<WebApplication> HostAsync(ILedgerStore store)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IClock>(new TrueBalance.Tests.Ledger.FakeClock());
        builder.Services.AddSingleton(store);
        builder.Services.AddSingleton<IImportStore>(new FakeImportStore());
        builder.Services.AddSingleton<IBookSettingsStore>(new FixedYearSettings());
        builder.Services.AddSingleton<ITaxMapCatalog>(new RangeTaxMaps());
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        builder.Services.AddSingleton<IMileageLogStore>(new FakeMileageLogStore());
        builder.Services.AddSingleton<IExpenseStore>(new FakeExpenseStore());
        builder.Services.AddSingleton<IVendorStore>(new FakeVendorStore());
        builder.Services.AddSingleton<IVendorPaymentStore>(new FakeVendorPaymentStore());
        builder.Services.AddSingleton<IReportExporter>(new ReportFileExporter());
        builder.Services.AddSingleton<IExportFileWriter>(new TrueBalance.Tests.Fakes.FakeExportFileWriter(Path.Combine(Path.GetTempPath(), "tb-range-tests", Guid.NewGuid().ToString("N"))));
        builder.Services.AddScoped<ICpaPacketExporter, CpaPacketExporter>();
        builder.Services.AddDbContext<OfflineCPADbContext>(o => o.UseInMemoryDatabase("report-range-" + Guid.NewGuid()));
        builder.Services.AddScoped<Application.Papers.Ports.IPaperStore, Infrastructure.Papers.Templates.EfPaperStore>();
        new ReportEndpoints().AddServices(builder.Services);
        var app = builder.Build();
        new ReportEndpoints().Map(app);
        await app.StartAsync();
        return app;
    }

    private sealed class Books : SqliteStoreTestBase
    {
        public async Task Run(Func<OfflineCPADbContext, Task> body)
        {
            using var provider = Provider();
            using var scope = new Scope(provider);
            await body(scope.Db);
        }
    }

    private sealed class FixedYearSettings : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = 2026 });
    }

    private sealed class RangeTaxMaps : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(
            chart, taxYear,
            new List<string> { "1120S-20" },
            new HashSet<string> { "1120S-20" },
            new Dictionary<string, string> { ["5000"] = "1120S-20" },
            new Dictionary<string, string> { ["1120S-20"] = "Line 20" });

        public int LatestYear(string chart) => 2026;

        public IReadOnlyList<int> YearsFor(string chart) => [2026];

        public decimal Form1099Threshold(int taxYear) => 25m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 25m;
            sourceUrl = "https://www.irs.gov/pub/irs-pdf/i1099mec.pdf";
            return taxYear == 2026;
        }
    }
}
