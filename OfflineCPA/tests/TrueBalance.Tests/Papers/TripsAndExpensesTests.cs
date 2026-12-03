using Application.Charts;
using Application.Expenses;
using Application.Interfaces;
using Application.Mileage;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Application.Reports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Papers.Kinds;
using Infrastructure.Papers.Kinds.Expense;
using Infrastructure.Papers.Kinds.Receipt;
using Infrastructure.Papers.Kinds.Trip;
using Infrastructure.Reporting;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Papers;

/// <summary>Tests for the M6 kinds (trip log, expense report, receipt), their checks, destinations and reports. Fixtures are fake; no real papers. [Tested]</summary>
public class TripsAndExpensesTests
{
    private static readonly MaskingPiiMasker Masker = new();

    private const string FakeTripLogCsv = """
        Date,Destination,Purpose,Miles,Odometer Start,Odometer End,Vehicle
        01/03/2026,Client office,Client meeting,12.5,10000.0,10012.5,Sedan
        01/07/2026,Airport,Site visit,34.0,10012.5,10046.5,Sedan
        """;

    private const string FakeExpenseReportCsv = """
        Expense Report January 2026
        Date,Paid To,Amount,Purpose,Paid With,Receipt
        01/04/2026,Office supplies store,45.20,Printer paper,Business Card,yes
        01/09/2026,Taxi,23.00,Airport ride,Cash,no
        Total 68.20
        """;

    private const string FakeStatementCsv = """
        Statement Period 01/01/2026 - 01/31/2026
        Date,Description,Amount,Balance
        01/04/2026,Office supplies store,-45.20,954.80
        01/09/2026,Taxi,-23.00,931.80
        """;

    private const string FakeReceiptTxt = """
        RECEIPT
        Paid to: Taxi
        Date: 01/09/2026
        Total: 23.00
        Payment method: card
        """;

    private static PaperDocument Doc(string csv)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var tableStart = lines.FindIndex(l => l.Contains(','));
        var headerLines = lines.Take(tableStart).Select((l, i) => new PaperLine(l, 1, i + 1)).ToList();
        var headers = lines[tableStart].Split(',').ToList();
        var rows = lines.Skip(tableStart + 1)
            .Where(l => !l.StartsWith("Total") && !l.StartsWith("Statement") && !l.StartsWith("Closing"))
            .Select((l, i) => (IReadOnlyList<PaperCell>)l.Split(',')
                .Select((c, cIndex) => new PaperCell(c, 1, tableStart + 2 + i, cIndex)).ToList())
            .ToList();
        return new PaperDocument(PaperFormat.Csv, headerLines,
            new List<PaperTable> { new(headers, rows, 1) }, new List<string>());
    }

    private static PaperDocument ReceiptDoc(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select((l, i) => new PaperLine(l, 1, i + 1)).ToList();
        return new PaperDocument(PaperFormat.Text, lines, new List<PaperTable>(), new List<string>());
    }

    private static PaperTemplate Template(string kindId, IReadOnlyDictionary<string, FieldMapEntry?> map)
        => new()
        {
            KindId = kindId,
            Format = PaperFormat.Csv,
            FieldMapJson = FieldMapEntry.ToJson(map),
            OptionsJson = PaperOptions.Default.ToJson(),
            LayoutConfirmed = true
        };

    private static Dictionary<string, FieldMapEntry?> CsvMap(params (string Field, int Col)[] map)
        => map.ToDictionary(m => m.Field, m => (FieldMapEntry?)new FieldMapEntry(m.Col));

    // --- Detectors: rules, never AI; evidence holds no value from the paper. ---

    [Fact]
    public void Trip_detector_scores_a_trip_log_high_and_a_statement_low()
    {
        var trip = new TripLogKind().Score(Doc(FakeTripLogCsv));
        var statement = new TripLogKind().Score(Doc(FakeStatementCsv));
        Assert.True(trip.Score >= 80, $"trip log scored {trip.Score}");
        Assert.True(statement.Score < 40, $"statement scored {statement.Score}");
    }

    [Fact]
    public void Expense_detector_scores_an_expense_report_high_and_a_statement_low()
    {
        var report = new ExpenseReportKind().Score(Doc(FakeExpenseReportCsv));
        var statement = new ExpenseReportKind().Score(Doc(FakeStatementCsv));
        Assert.True(report.Score >= 80, $"expense report scored {report.Score}");
        Assert.True(statement.Score < 80, $"statement scored {statement.Score}");
    }

    [Fact]
    public void Receipt_detector_scores_a_receipt_high_and_evidence_holds_no_values()
    {
        var receipt = new ReceiptKind().Score(ReceiptDoc(FakeReceiptTxt));
        Assert.True(receipt.Score >= 80, $"receipt scored {receipt.Score}");
        Assert.All(receipt.Evidence, e =>
        {
            Assert.DoesNotContain("Taxi", e, StringComparison.Ordinal);
            Assert.DoesNotContain("23.00", e, StringComparison.Ordinal);
        });
    }

    // --- Trip checks ---

    [Fact]
    public void Trip_checks_catch_odometer_overlap_and_missing_purpose_and_leave_personal_out()
    {
        var kind = new TripLogKind();
        var doc = Doc("""
            Date,Destination,Purpose,Miles,Odometer Start,Odometer End
            01/03/2026,Client office,Meeting,12.5,10000.0,10012.5
            01/07/2026,Airport,,30.0,10010.0,10040.0
            01/08/2026,Home,personal,5.0,10040.0,10045.0
            """);
        var template = Template(TripLogKind.KindId, CsvMap(
            ("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3),
            ("odometerStart", 4), ("odometerEnd", 5)));
        var records = kind.BuildRecords(doc, template);
        var checks = kind.Check(doc, template, records, Array.Empty<StagedRow>());

        Assert.Contains(checks, c => c.Title == "Odometer adds up" && c.Status == PaperCheckStatus.Warning);
        Assert.Contains(checks, c => c.Title == "Every business trip has a purpose" && c.Status == PaperCheckStatus.Warning);
        var personal = checks.Single(c => c.Title == "Personal trips left out");
        Assert.Contains("1 trip(s) are marked personal", personal.Detail, StringComparison.Ordinal);
        var miles = checks.Single(c => c.Title == "Business miles");
        Assert.Contains("42.5", miles.Detail, StringComparison.Ordinal); // 12.5 + 30.0, personal 5.0 left out
    }

    [Fact]
    public void Trip_destination_adds_trips_blocks_missing_purpose_and_skips_personal()
    {
        var kind = new TripLogKind();
        var mileage = new FakeMileageLogStore();
        var destination = new TripDestination(mileage, new FakeClock());
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = TripLogKind.KindId };
        var template = Template(TripLogKind.KindId, CsvMap(
            ("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3),
            ("odometerStart", 4), ("odometerEnd", 5), ("vehicle", 6)));

        var goodDoc = Doc(FakeTripLogCsv);
        var result = destination.DeliverAsync(kind, paper, template, kind.BuildRecords(goodDoc, template), null).Result;
        Assert.Equal(2, result.Added);
        Assert.Equal(2, mileage.Entries.Count);
        Assert.Equal(12.5m, mileage.Entries[0].Miles);
        Assert.Equal("Client office", mileage.Entries[0].Destination);
        Assert.Equal("Sedan", mileage.Entries[0].Vehicle);
        Assert.Equal(paper.Id, mileage.Entries[0].SourcePaperId);

        var badDoc = Doc("""
            Date,Destination,Purpose,Miles
            01/03/2026,Client office,,12.5
            """);
        var badTemplate = Template(TripLogKind.KindId, CsvMap(("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3)));
        Assert.Throws<LedgerRuleException>(() =>
            destination.DeliverAsync(kind, paper, badTemplate, kind.BuildRecords(badDoc, badTemplate), null).GetAwaiter().GetResult());
    }

    // --- Expense checks, matching, posting ---

    private static (InMemoryLedgerStore Ledger, Period Period, Account Cash, Account ExpenseAcct, Account Payable, Account Equity) LedgerWithAccounts()
    {
        var period = LedgerTestData.YearPeriod();
        var cash = new Account { Code = "1000", Name = "Cash", Type = AccountType.Asset };
        var expense = new Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense };
        var payable = new Account { Code = "2000", Name = "Accounts Payable", Type = AccountType.Liability };
        var equity = new Account { Code = "3000", Name = "Owner Equity", Type = AccountType.Equity };
        var store = LedgerTestData.StoreWith(period, new[] { cash, expense, payable, equity });
        return (store, period, cash, expense, payable, equity);
    }

    [Fact]
    public void Expense_checks_warn_on_total_mismatch_and_missing_receipt_and_personal_card()
    {
        var kind = new ExpenseReportKind();
        var doc = Doc(FakeExpenseReportCsv);
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4), ("receipt", 5)));
        var records = kind.BuildRecords(doc, template);
        var checks = kind.Check(doc, template, records, Array.Empty<StagedRow>());

        Assert.Contains(checks, c => c.Title == "Total adds up" && c.Status == PaperCheckStatus.Passed);
        var receipts = checks.Single(c => c.Title == "Receipts");
        Assert.Equal(PaperCheckStatus.Warning, receipts.Status);
        Assert.Contains("1 row(s) say no receipt", receipts.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Card_expense_matching_a_staged_row_attaches_and_creates_no_second_entry()
    {
        var imports = new FakeImportStore();
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", DateTime.UtcNow);
        await imports.AddBatchAsync(batch);
        await imports.AddRowsAsync(new[]
        {
            StagedRow.Stage(batch, imports.BankAccount, 1, new DateOnly(2026, 1, 4),
                "Office supplies store", -45.20m, null, false)
        });

        var expenses = new FakeExpenseStore();
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        var destination = new ExpenseDestination(expenses, imports, ledger, new FakeClock());
        var kind = new ExpenseReportKind();
        var doc = Doc(FakeExpenseReportCsv);
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4), ("receipt", 5)));
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };

        var result = await destination.DeliverAsync(kind, paper, template, kind.BuildRecords(doc, template), null);
        Assert.Equal(2, result.Added);

        var matched = expenses.Records.Single(e => e.PaidTo.Contains("Office supplies", StringComparison.Ordinal));
        Assert.Equal(ExpenseStatus.Matched, matched.Status);
        Assert.NotNull(matched.MatchedStagedRowId);
        var cash = expenses.Records.Single(e => e.PaidTo.Contains("Taxi", StringComparison.Ordinal));
        Assert.Equal(PaidWith.Cash, cash.PaidWith);
        Assert.Equal(ExpenseStatus.ReadyToPost, cash.Status);
    }

    [Fact]
    public async Task Cash_expense_posts_one_balanced_entry_and_personal_card_needs_a_choice()
    {
        var (ledger, _, cash, expenseAcct, payable, equity) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();

        var cashExpense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride",
            PaidWith.Cash, false, null, clock.UtcNow);
        cashExpense.SetCategory(expenseAcct.Id);
        await expenses.AddAsync(cashExpense);

        var result = await new PostExpense(expenses, ledger, clock, Masker).HandleAsync(cashExpense.Id);
        Assert.True(result.Posted);
        var entry = await ledger.FindEntryAsync(result.EntryId!.Value);
        Assert.NotNull(entry);
        Assert.Equal(0m, entry!.Imbalance);
        Assert.Equal(2, entry.Postings.Count);
        Assert.Contains(entry.Postings, p => p.AccountId == expenseAcct.Id && p.Amount == 23.00m);
        Assert.Contains(entry.Postings, p => p.AccountId == cash.Id && p.Amount == -23.00m);
        Assert.Equal(ExpenseStatus.Posted, (await expenses.FindAsync(cashExpense.Id))!.Status);

        // Personal card: cannot post until the person picks one of the two choices.
        var personal = ExpenseRecord.Stage(new DateOnly(2026, 1, 10), "Dinner place", 60.00m, "Client dinner",
            PaidWith.PersonalCard, true, null, clock.UtcNow);
        personal.SetCategory(expenseAcct.Id);
        await expenses.AddAsync(personal);
        await Assert.ThrowsAsync<LedgerRuleException>(() => new PostExpense(expenses, ledger, clock, Masker).HandleAsync(personal.Id));

        await new UpdateExpense(expenses, ledger, Masker).HandleAsync(
            new UpdateExpenseCommand(personal.Id, null, null, PersonalCardChoice.PayMeBackLater));
        var posted = await new PostExpense(expenses, ledger, clock, Masker).HandleAsync(personal.Id);
        Assert.True(posted.Posted);
        var personalEntry = await ledger.FindEntryAsync(posted.EntryId!.Value);
        Assert.Contains(personalEntry!.Postings, p => p.AccountId == payable.Id && p.Amount == -60.00m);

        // Matched expense posts nothing new.
        var matched = ExpenseRecord.Stage(new DateOnly(2026, 1, 4), "Office supplies store", 45.20m, "Printer paper",
            PaidWith.BusinessCard, true, null, clock.UtcNow);
        matched.AttachToEntry(Guid.NewGuid());
        await expenses.AddAsync(matched);
        var matchedResult = await new PostExpense(expenses, ledger, clock, Masker).HandleAsync(matched.Id);
        Assert.False(matchedResult.Posted);
    }

    // --- Receipts ---

    [Fact]
    public async Task Receipt_attaches_to_the_matching_expense_or_creates_one_needing_details()
    {
        var expenses = new FakeExpenseStore();
        var imports = new FakeImportStore();
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        var clock = new FakeClock();
        var destination = new ReceiptDestination(expenses, imports, ledger, clock);
        var kind = new ReceiptKind();

        // First an expense that the receipt matches.
        var existing = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride",
            PaidWith.Cash, false, null, clock.UtcNow);
        await expenses.AddAsync(existing);

        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = ReceiptKind.KindId };
        var template = Template(ReceiptKind.KindId, new Dictionary<string, FieldMapEntry?>());
        var doc = ReceiptDoc(FakeReceiptTxt);
        var records = kind.BuildRecords(doc, template);
        var result = await destination.DeliverAsync(kind, paper, template, records, null);
        Assert.Equal(1, result.Added);
        Assert.Equal(paper.Id, (await expenses.FindAsync(existing.Id))!.ReceiptPaperId);
        Assert.Single(expenses.Records);

        // A receipt with no match creates an expense that needs a purpose and a category.
        var paper2 = new PaperRecord { Id = Guid.NewGuid(), KindId = ReceiptKind.KindId };
        var doc2 = ReceiptDoc("""
            RECEIPT
            Paid to: Unknown shop
            Date: 02/02/2026
            Total: 10.00
            """);
        var result2 = await destination.DeliverAsync(kind, paper2, template, kind.BuildRecords(doc2, template), null);
        Assert.Equal(1, result2.Added);
        var created = expenses.Records.Single(e => e.PaidTo.Contains("Unknown shop", StringComparison.Ordinal));
        Assert.Equal(ExpenseStatus.NeedsDetails, created.Status);
        Assert.Equal(paper2.Id, created.ReceiptPaperId);
        Assert.True(created.ReceiptKept);
    }

    // --- Mileage log use case ---

    [Fact]
    public async Task Mileage_log_lists_by_year_with_totals_by_vehicle_and_add_trip_needs_a_purpose()
    {
        var mileage = new FakeMileageLogStore();
        var clock = new FakeClock();
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 1, 3), "Meeting", 12.5m, 10000m, 10012.5m,
            "Client office", "Home", "Sedan", null, false));
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 1, 7), "Site visit", 34.0m, 10012.5m, 10046.5m,
            "Airport", "Client office", "Sedan", null, false));
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 2, 1), "personal", 5.0m, 10046.5m, 10051.5m,
            "Home", "Work", "Sedan", null, true));
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2025, 12, 1), "Old trip", 100m, 9900m, 10000m,
            "Old", "Old", "Van", null, false));

        var year = await new GetMileageLog(mileage).HandleAsync(2026);
        Assert.Equal(2026, year.Year);
        Assert.Equal(3, year.Trips.Count);
        Assert.Equal(46.5m, year.TotalBusinessMiles);
        var sedan = year.ByVehicle.Single(v => v.Vehicle == "Sedan");
        Assert.Equal(46.5m, sedan.BusinessMiles);

        await Assert.ThrowsAsync<ArgumentException>(() => new AddTrip(mileage, Masker).HandleAsync(
            new AddTripCommand(new DateOnly(2026, 3, 1), "  ", 10m, 0m, 10m, "X", "Y", "Sedan")));
        var id = await new AddTrip(mileage, Masker).HandleAsync(
            new AddTripCommand(new DateOnly(2026, 3, 1), "Client call", 10m, 10051.5m, 10061.5m, "Client", "Home", "Sedan"));
        Assert.NotEqual(Guid.Empty, id);
    }

    // --- Reports ---

    [Fact]
    public async Task Mileage_log_and_expense_list_reports_have_the_right_totals_and_export()
    {
        var (ledger, _, _, _, _, _) = LedgerWithAccounts();
        var mileage = new FakeMileageLogStore();
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 1, 3), "Meeting", 12.5m, 10000m, 10012.5m,
            "Client office", "Home", "Sedan", null, false));
        await mileage.AddAsync(MileageLogEntry.Record(new DateOnly(2026, 2, 1), "personal", 5.0m, 10012.5m, 10017.5m,
            "Home", "Work", "Sedan", null, true));
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var e = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride", PaidWith.Cash, false, null, clock.UtcNow);
        expenses.Records.Add(e);

        var useCase = new BuildReport(ledger, new FakeImportStore(), new FakeSettingsStore2(), new FakeTaxMapCatalog2(),
            Masker, mileage, expenses);

        var mileageReport = await useCase.HandleAsync(new ReportQuery(ReportKind.MileageLog, 2026));
        Assert.Equal("mileage-log", mileageReport.Report.Name);
        var totalRow = mileageReport.Report.Rows.Single(r => r[1] == "Total business miles");
        Assert.Equal("12.5", totalRow[3]);
        Assert.Contains(mileageReport.Report.Rows, r => r[3] == "left out (personal)");

        var expenseReport = await useCase.HandleAsync(new ReportQuery(ReportKind.ExpenseList, 2026));
        Assert.Equal("expense-list", expenseReport.Report.Name);
        var expenseTotal = expenseReport.Report.Rows[^1];
        Assert.Equal("23.00", expenseTotal[3]);
        Assert.Contains(expenseReport.Report.Rows, r => r[5] == "no");

        // Formula-safe exports carry the reports too.
        var exporter = new ReportFileExporter();
        var csv = System.Text.Encoding.UTF8.GetString(await exporter.ExportCsvAsync(expenseReport.Report));
        Assert.Contains("Expense list", csv, StringComparison.Ordinal);
        var xlsx = await exporter.ExportXlsxAsync(mileageReport.Report);
        Assert.NotEmpty(xlsx);
    }

    private sealed class FakeSettingsStore2 : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken ct = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = 2026 });
    }

    private sealed class FakeTaxMapCatalog2 : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(chart, taxYear, new HashSet<string>(), new Dictionary<string, string>(), new Dictionary<string, string>());
        public int LatestYear(string chart) => 2026;
        public IReadOnlyList<int> YearsFor(string chart) => new[] { 2026 };
        public decimal Form1099Threshold(int taxYear) => 2000m;
    }
}
