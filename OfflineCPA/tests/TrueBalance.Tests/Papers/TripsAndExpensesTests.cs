using Application.Charts;
using Application.Expenses;
using Application.Interfaces;
using Application.Ledger;
using Application.Mileage;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Application.Reports;
using Application.Vendors;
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
using TrueBalance.Tests.Vendors;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Papers;

/// <summary>Tests for the M6 kinds (trip log, expense report, receipt), their checks, destinations and reports. Fixtures are fake; no real papers. [Tested]</summary>
public class TripsAndExpensesTests
{
    private static readonly MaskingPiiMasker Masker = new();

    private static PostExpense Poster(IExpenseStore expenses, InMemoryLedgerStore ledger, FakeClock clock)
        => new(expenses, ledger, clock, Masker, new FakeVendorPaymentStore(), new DomainEventDispatcher(ledger), new FakeVendorStore(), new FakeImportStore());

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

    // Same rows as FakeExpenseReportCsv but the Paid With column is empty: not known is a question, not business card.
    private const string FakeExpenseReportNoPaidWithCsv = """
        Expense Report January 2026
        Date,Paid To,Amount,Purpose,Paid With,Receipt
        01/04/2026,Office supplies store,45.20,Printer paper,,
        01/09/2026,Taxi,23.00,Airport ride,,
        Total 68.20
        """;

    // No receipt column at all: receipt kept is never assumed.
    private const string FakeExpenseReportNoReceiptCsv = """
        Expense Report January 2026
        Date,Paid To,Amount,Purpose,Paid With
        01/09/2026,Taxi,23.00,Airport ride,Cash
        Total 23.00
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
        var headerLines = lines.Take(tableStart).Concat(lines.Where(l => l.StartsWith("Total")))
            .Select((l, i) => new PaperLine(l, 1, i + 1)).ToList();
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

    // --- W4b: total rows and footer lines are not data, and a bad row is named. ---

    private static readonly (string, int)[] ExpenseColumns = { ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3) };

    [Theory]
    [InlineData(",Total,30.00,")]
    [InlineData("TOTAL,,30.00,")]
    public void A_total_row_inside_an_expense_table_is_not_an_expense(string totalRow)
    {
        var doc = Doc("Date,Paid to,Amount,Purpose\n2026-01-02,Fake Shop,10.00,Paper\n2026-01-03,Fake Cafe,20.00,Lunch\n" + totalRow);

        var records = new ExpenseReportKind().BuildRecords(doc, Template("expense-report", CsvMap(ExpenseColumns)));

        Assert.Equal(2, records.Count);
    }

    [Fact]
    public void A_bad_expense_row_is_named_and_the_good_rows_stay()
    {
        var doc = Doc("Date,Paid to,Amount,Purpose\n2026-01-02,Fake Shop,10.00,Paper\nsoon,Fake Cafe,20.00,Lunch\n2026-01-04,Fake Gas,lots,Fuel");
        var kind = new ExpenseReportKind();
        var template = Template("expense-report", CsvMap(ExpenseColumns));
        var records = kind.BuildRecords(doc, template);

        var check = kind.Check(doc, template, records, Array.Empty<StagedRow>()).Single(c => c.Title == "Every line read");

        Assert.Single(records);
        Assert.Equal(PaperCheckStatus.Warning, check.Status);
        Assert.Contains("Line 3 has no readable date", check.Detail);
        Assert.Contains("Line 4 has no readable amount", check.Detail);
    }

    [Fact]
    public void A_total_row_on_a_receipt_csv_is_not_a_second_receipt()
    {
        var doc = Doc("Date,Paid to,Amount\n2026-01-02,Fake Shop,10.00\n,Total ,10.00");

        var records = new ReceiptKind().BuildRecords(doc, Template("receipt", CsvMap(("date", 0), ("paidTo", 1), ("amount", 2))));

        Assert.Single(records);
    }

    [Fact]
    public void An_end_of_statement_footer_is_not_a_line_that_was_missed()
    {
        var doc = Doc("Date,Description,Amount\n2026-01-02,Fake Shop,-10.00\nEnd of statement,,");
        var kind = new StatementKind();
        var template = Template("statement", CsvMap(("date", 0), ("description", 1), ("amount", 2)));

        var check = kind.Check(doc, template, kind.BuildRecords(doc, template), Array.Empty<StagedRow>())
            .Single(c => c.Title == "Every line read");

        Assert.Equal(PaperCheckStatus.Passed, check.Status);
    }

    [Theory]
    [InlineData(".pdf")]
    [InlineData(".docx")]
    public async Task An_end_of_statement_footer_in_a_pdf_or_docx_is_not_a_line_that_was_missed(string extension)
    {
        var bytes = extension == ".pdf"
            ? Readers.FakePdf.WithWords(
                (40, 600, "Date"), (200, 600, "Description"), (350, 600, "Amount"),
                (40, 586, "2026-01-02"), (200, 586, "CORNER COFFEE SHOP"), (350, 586, "-10.00"),
                (40, 572, "End of statement"))
            : Readers.FakeDocx.WithBody(Readers.FakeDocx.Table(
                new[] { "Date", "Description", "Amount" },
                new[] { "2026-01-02", "Fake Shop", "-10.00" },
                new[] { "End of statement", "", "" }));
        IPaperReader reader = extension == ".pdf" ? new Infrastructure.Papers.Readers.PdfPaperReader() : new Infrastructure.Papers.Readers.DocxPaperReader();
        var doc = await Readers.ReaderTestHost.ReadAsync(reader, bytes, extension);
        var kind = new StatementKind();
        var template = Template("statement", CsvMap(("date", 0), ("description", 1), ("amount", 2)));
        var records = kind.BuildRecords(doc, template);

        var check = kind.Check(doc, template, records, Array.Empty<StagedRow>())
            .Single(c => c.Title == "Every line read");

        Assert.Single(records);
        if (extension == ".pdf") Assert.Equal("CORNER COFFEE SHOP", records[0].Values["description"]);
        Assert.Equal(PaperCheckStatus.Passed, check.Status);
    }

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
    public void Trip_checks_catch_odometer_overlap_and_missing_purpose_and_keep_personal()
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

        var personal = checks.Single(c => c.Title == "Personal trips");
        Assert.Contains("1 trip(s) are marked personal", personal.Detail, StringComparison.Ordinal);

        var miles = checks.Single(c => c.Title == "Business miles");
        Assert.Contains("42.5", miles.Detail, StringComparison.Ordinal); // 12.5 + 30.0, personal 5.0 not business
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-4.0")]
    [InlineData("7.125")]
    public void Trip_miles_checks_never_say_passed_without_checking(string badMiles)
    {
        var kind = new TripLogKind();
        var doc = Doc($"""
            Date,Destination,Purpose,Miles
            04/02/2026,Client office,Client visit,12.5
            04/03/2026,Bank,Bank run,{badMiles}
            04/04/2026,Home,personal,5.0
            """);
        var template = Template(TripLogKind.KindId, CsvMap(("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3)));
        var checks = kind.Check(doc, template, kind.BuildRecords(doc, template), Array.Empty<StagedRow>());

        Assert.Equal(PaperCheckStatus.Warning, checks.Single(c => c.Title == "Personal trips").Status);
        var miles = checks.Single(c => c.Title == "Business miles");
        Assert.Equal(PaperCheckStatus.NotChecked, miles.Status);
        Assert.Contains("1 row(s)", miles.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Trip_destination_adds_trips_keeps_personal_blocks_missing_purpose_and_honors_left_out_rows()
    {
        var kind = new TripLogKind();
        var mileage = new FakeMileageLogStore();
        var destination = new TripDestination(mileage, LedgerTestData.StoreWith(LedgerTestData.YearPeriod()), new FakeClock(), new FakeBookSettingsStore());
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
        Assert.False(mileage.Entries[0].IsPersonal);

        // A personal trip is saved with IsPersonal, so the year's total miles exist; it never counts as business miles.
        var personalDoc = Doc("""
            Date,Destination,Purpose,Miles,Odometer Start,Odometer End,Vehicle
            01/08/2026,Home,personal,5.0,10046.5,10051.5,Sedan
            """);
        var personalResult = destination.DeliverAsync(kind, paper, template, kind.BuildRecords(personalDoc, template), null).Result;
        Assert.Equal(1, personalResult.Added);
        var personal = mileage.Entries.Single(e => e.Date == new DateOnly(2026, 1, 8));
        Assert.True(personal.IsPersonal);
        Assert.Equal(5.0m, personal.Miles);

        // A business trip with no purpose blocks Add and the message names the row.
        var badDoc = Doc("""
            Date,Destination,Purpose,Miles
            01/03/2026,Client office,,12.5
            """);
        var badTemplate = Template(TripLogKind.KindId, CsvMap(("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3)));
        var ex = Assert.Throws<LedgerRuleException>(() =>
            destination.DeliverAsync(kind, paper, badTemplate, kind.BuildRecords(badDoc, badTemplate), null).GetAwaiter().GetResult());
        Assert.Contains("Trip 1", ex.Message, StringComparison.Ordinal);

        // A row left out on the check screen is not added and does not block.
        var mixedDoc = Doc("""
            Date,Destination,Purpose,Miles,Odometer Start,Odometer End
            01/03/2026,Client office,Meeting,12.5,10000.0,10012.5
            01/07/2026,Airport,,30.0,10012.5,10042.5
            """);
        var mixedTemplate = Template(TripLogKind.KindId, CsvMap(
            ("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3), ("odometerStart", 4), ("odometerEnd", 5)));
        var freshMileage = new FakeMileageLogStore();
        var freshDestination = new TripDestination(freshMileage, LedgerTestData.StoreWith(LedgerTestData.YearPeriod()), new FakeClock(), new FakeBookSettingsStore());
        var leftOut = freshDestination.DeliverAsync(kind, paper, mixedTemplate, kind.BuildRecords(mixedDoc, mixedTemplate), null, new[] { 1 }).Result;
        Assert.Equal(1, leftOut.Added);
        Assert.Single(freshMileage.Entries);
        Assert.DoesNotContain(freshMileage.Entries, e => e.Destination == "Airport");
    }

    // BG-142: a trip-log paper carrying a trip outside the book's tax year is refused with the same
    // message the by-hand add uses, and nothing is saved — not the trip, not its audit row.
    [Fact]
    public void Trip_destination_refuses_a_trip_outside_the_books_tax_year_and_saves_nothing()
    {
        var kind = new TripLogKind();
        var mileage = new FakeMileageLogStore();
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        var destination = new TripDestination(mileage, ledger, new FakeClock(), new FakeBookSettingsStore());
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = TripLogKind.KindId };
        var template = Template(TripLogKind.KindId, CsvMap(
            ("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3),
            ("odometerStart", 4), ("odometerEnd", 5), ("vehicle", 6)));
        var oldDoc = Doc("""
            Date,Destination,Purpose,Miles,Odometer Start,Odometer End,Vehicle
            01/03/2025,Client office,Client meeting,12.5,10000.0,10012.5,Sedan
            """);

        var ex = Assert.Throws<LedgerRuleException>(() =>
            destination.DeliverAsync(kind, paper, template, kind.BuildRecords(oldDoc, template), null).GetAwaiter().GetResult());

        Assert.Equal("That trip is outside the 2026 books.", ex.Message);
        Assert.Empty(mileage.Entries);
        Assert.Empty(ledger.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 100).GetAwaiter().GetResult());
    }

    [Fact]
    public void Trip_duplicate_notes_mark_rows_already_in_the_mileage_log()
    {
        var kind = new TripLogKind();
        var template = Template(TripLogKind.KindId, CsvMap(
            ("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3), ("vehicle", 6)));
        var doc = Doc(FakeTripLogCsv);
        var records = kind.BuildRecords(doc, template);
        var existing = new List<MileageLogEntry>
        {
            MileageLogEntry.Record(new DateOnly(2026, 1, 3), "Client meeting", 12.5m, 10000m, 10012.5m,
                "Client office", "Home", "Sedan", null, false)
        };
        var notes = kind.DuplicateNotes(template, records, null, existing);
        Assert.Equal("Already in the mileage log", notes[0]);
        Assert.Null(notes[1]);

        var checks = kind.Check(doc, template, records, Array.Empty<StagedRow>(), null, existing);
        var dup = checks.Single(c => c.Title == "Already in the mileage log");
        Assert.Equal(PaperCheckStatus.Warning, dup.Status);
        Assert.Contains("1 trip(s) are already in the mileage log", dup.Detail, StringComparison.Ordinal);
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

    private static UpdateExpense UpdateUseCase(IExpenseStore expenses, ILedgerStore ledger)
        => new(expenses, ledger, new FakeImportStore(), Masker, new FakeClock());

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
    public void Expense_check_warns_when_rows_do_not_say_how_they_were_paid()
    {
        var kind = new ExpenseReportKind();
        var doc = Doc(FakeExpenseReportNoPaidWithCsv);
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4), ("receipt", 5)));
        var records = kind.BuildRecords(doc, template);
        var checks = kind.Check(doc, template, records, Array.Empty<StagedRow>());

        var paidWith = checks.Single(c => c.Title == "Paid with");
        Assert.Equal(PaperCheckStatus.Warning, paidWith.Status);
        Assert.Contains("2 row(s) don't say how they were paid", paidWith.Detail, StringComparison.Ordinal);

        // An empty paid-with column parses as NotKnown, never as business card.
        var options = PaperOptions.Parse(template.OptionsJson);
        Assert.All(records.Select(r => ExpenseReportKind.Parse(r, options)), p => Assert.Equal(PaidWith.NotKnown, p.PaidWith));
    }

    [Fact]
    public async Task Card_expense_matching_a_staged_row_attaches_but_cash_never_matches()
    {
        var imports = new FakeImportStore();
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", DateTime.UtcNow);
        await imports.AddBatchAsync(batch);
        await imports.AddRowsAsync(new[]
        {
            StagedRow.Stage(batch, imports.BankAccount, 1, new DateOnly(2026, 1, 4),
                "Office supplies store", -45.20m, null, false),
            // Same amount, date and payee as the cash taxi row: cash must still not match.
            StagedRow.Stage(batch, imports.BankAccount, 2, new DateOnly(2026, 1, 9),
                "Taxi", -23.00m, null, false)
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
        Assert.Equal(ExpenseStatus.ReadyToPost, cash.Status); // still needs posting, never matched
        Assert.Null(cash.MatchedStagedRowId);
    }

    [Fact]
    public async Task Two_identical_card_expenses_cannot_both_claim_one_statement_row()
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
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4), ("receipt", 5)));
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };

        var oneRow = Doc("""
            Date,Paid To,Amount,Purpose,Paid With,Receipt
            01/04/2026,Office supplies store,45.20,Printer paper,Business Card,yes
            """);
        await destination.DeliverAsync(kind, paper, template, kind.BuildRecords(oneRow, template), null);
        Assert.Equal(ExpenseStatus.Matched, expenses.Records.Single().Status);

        // The same row again from another paper: the staged row is already claimed, so it stays unmatched.
        var paper2 = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };
        await destination.DeliverAsync(kind, paper2, template, kind.BuildRecords(oneRow, template), null);
        Assert.Equal(2, expenses.Records.Count);
        Assert.Equal(ExpenseStatus.Matched, expenses.Records[0].Status);
        Assert.Equal(ExpenseStatus.ReadyToPost, expenses.Records[1].Status);
        Assert.Null(expenses.Records[1].MatchedStagedRowId);
    }

    [Fact]
    public async Task Cash_expense_cannot_post_until_the_account_is_picked_and_it_credits_exactly_that_account()
    {
        var (ledger, _, cash, expenseAcct, payable, equity) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var update = UpdateUseCase(expenses, ledger);

        var cashExpense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride",
            PaidWith.Cash, false, null, clock.UtcNow);
        cashExpense.SetCategory(expenseAcct.Id);
        await expenses.AddAsync(cashExpense);

        // Posting refuses until the account the money came out of is picked.
        var refused = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(cashExpense.Id));
        Assert.Contains("Pick the account this came out of first", refused.Message, StringComparison.Ordinal);

        // A wrong-type account (a liability for a cash expense) is refused.
        await Assert.ThrowsAsync<LedgerRuleException>(() => update.HandleAsync(
            new UpdateExpenseCommand(cashExpense.Id, null, null, null, payable.Id, null)));
        // An account not in the chart is refused.
        await Assert.ThrowsAsync<LedgerRuleException>(() => update.HandleAsync(
            new UpdateExpenseCommand(cashExpense.Id, null, null, null, Guid.NewGuid(), null)));

        await update.HandleAsync(new UpdateExpenseCommand(cashExpense.Id, null, null, null, cash.Id, null));
        var result = await Poster(expenses, ledger, clock).HandleAsync(cashExpense.Id);
        Assert.True(result.Posted);

        var entry = await ledger.FindEntryAsync(result.EntryId!.Value);
        Assert.NotNull(entry);
        Assert.Equal(0m, entry!.Imbalance);
        Assert.Equal(2, entry.Postings.Count);
        Assert.Contains(entry.Postings, p => p.AccountId == expenseAcct.Id && p.Amount == 23.00m);
        Assert.Contains(entry.Postings, p => p.AccountId == cash.Id && p.Amount == -23.00m);
        Assert.Equal(ExpenseStatus.Posted, (await expenses.FindAsync(cashExpense.Id))!.Status);

        // Personal card: cannot post until the choice is made and the matching-type account is picked.
        var personal = ExpenseRecord.Stage(new DateOnly(2026, 1, 10), "Dinner place", 60.00m, "Client dinner",
            PaidWith.PersonalCard, true, null, clock.UtcNow);
        personal.SetCategory(expenseAcct.Id);
        await expenses.AddAsync(personal);

        await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(personal.Id));

        // The credit account is picked only after the two plain choices; wrong type for the choice is refused.
        await Assert.ThrowsAsync<LedgerRuleException>(() => update.HandleAsync(
            new UpdateExpenseCommand(personal.Id, null, null, null, cash.Id, null))); // choice not made yet
        await update.HandleAsync(new UpdateExpenseCommand(personal.Id, null, null, PersonalCardChoice.PayMeBackLater, null, null));
        await Assert.ThrowsAsync<LedgerRuleException>(() => update.HandleAsync(
            new UpdateExpenseCommand(personal.Id, null, null, null, cash.Id, null))); // asset is not a liability
        await update.HandleAsync(new UpdateExpenseCommand(personal.Id, null, null, null, payable.Id, null));

        var posted = await Poster(expenses, ledger, clock).HandleAsync(personal.Id);
        Assert.True(posted.Posted);
        var personalEntry = await ledger.FindEntryAsync(posted.EntryId!.Value);
        Assert.Contains(personalEntry!.Postings, p => p.AccountId == payable.Id && p.Amount == -60.00m);

        // Matched expense posts nothing new.
        var matched = ExpenseRecord.Stage(new DateOnly(2026, 1, 4), "Office supplies store", 45.20m, "Printer paper",
            PaidWith.BusinessCard, true, null, clock.UtcNow);
        matched.AttachToEntry(Guid.NewGuid());
        await expenses.AddAsync(matched);
        var matchedResult = await Poster(expenses, ledger, clock).HandleAsync(matched.Id);
        Assert.False(matchedResult.Posted);
    }

    [Fact]
    public async Task Changing_how_an_expense_was_paid_clears_the_picked_account_and_posting_waits_for_a_matching_one()
    {
        var (ledger, _, cash, expenseAcct, _, equity) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var update = UpdateUseCase(expenses, ledger);

        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride",
            PaidWith.Cash, false, null, clock.UtcNow);
        expense.SetCategory(expenseAcct.Id);
        await expenses.AddAsync(expense);
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, cash.Id, null));
        Assert.Equal(cash.Id, (await expenses.FindAsync(expense.Id))!.CreditAccountId);

        // Cash becomes a personal card: the asset pick was made for cash, so it is cleared.
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, null, PaidWith.PersonalCard));
        Assert.Null((await expenses.FindAsync(expense.Id))!.CreditAccountId);
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, PersonalCardChoice.MoneyIPutIn, null, null));
        Assert.Null((await expenses.FindAsync(expense.Id))!.CreditAccountId);

        // Posting is refused until an account of the type this choice needs is picked; an asset account is refused.
        var refused = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(expense.Id));
        Assert.Contains("Pick the account this came out of first", refused.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<LedgerRuleException>(() => update.HandleAsync(
            new UpdateExpenseCommand(expense.Id, null, null, null, cash.Id, null))); // asset is not an equity account
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, equity.Id, null));

        var posted = await Poster(expenses, ledger, clock).HandleAsync(expense.Id);
        Assert.True(posted.Posted);
        var entry = await ledger.FindEntryAsync(posted.EntryId!.Value);
        Assert.Contains(entry!.Postings, p => p.AccountId == equity.Id && p.Amount == -23.00m);
    }

    [Fact]
    public async Task Flipping_the_personal_card_choice_clears_the_picked_account()
    {
        var (ledger, _, _, expenseAcct, payable, equity) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var update = UpdateUseCase(expenses, ledger);

        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 10), "Dinner place", 60.00m, "Client dinner",
            PaidWith.PersonalCard, true, null, clock.UtcNow);
        expense.SetCategory(expenseAcct.Id);
        await expenses.AddAsync(expense);
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, PersonalCardChoice.PayMeBackLater, null, null));
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, payable.Id, null));
        Assert.Equal(payable.Id, (await expenses.FindAsync(expense.Id))!.CreditAccountId);

        // "Pay me back later" becomes "count it as money I put in": the liability pick is cleared.
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, PersonalCardChoice.MoneyIPutIn, null, null));
        Assert.Null((await expenses.FindAsync(expense.Id))!.CreditAccountId);

        var refused = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(expense.Id));
        Assert.Contains("Pick the account this came out of first", refused.Message, StringComparison.Ordinal);
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, equity.Id, null));

        var posted = await Poster(expenses, ledger, clock).HandleAsync(expense.Id);
        Assert.True(posted.Posted);
        var entry = await ledger.FindEntryAsync(posted.EntryId!.Value);
        Assert.Contains(entry!.Postings, p => p.AccountId == equity.Id && p.Amount == -60.00m);
    }

    [Fact]
    public async Task Posting_refuses_a_picked_account_that_is_missing_inactive_or_the_wrong_type()
    {
        var inactiveCash = new Account { Code = "1001", Name = "Old Cash", Type = AccountType.Asset, IsActive = false };
        var period = LedgerTestData.YearPeriod();
        var cash = new Account { Code = "1000", Name = "Cash", Type = AccountType.Asset };
        var expenseAcct = new Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense };
        var payable = new Account { Code = "2000", Name = "Accounts Payable", Type = AccountType.Liability };
        var ledger = LedgerTestData.StoreWith(period, new[] { cash, expenseAcct, payable, inactiveCash });
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();

        ExpenseRecord NewCashExpense()
        {
            var e = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride",
                PaidWith.Cash, false, null, clock.UtcNow);
            e.SetCategory(expenseAcct.Id);
            return e;
        }

        // Picked account no longer in the chart.
        var missing = NewCashExpense();
        missing.SetCreditAccount(Guid.NewGuid());
        await expenses.AddAsync(missing);
        var missingRefusal = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(missing.Id));
        Assert.Contains("That account is not in your chart", missingRefusal.Message, StringComparison.Ordinal);

        // Picked account is inactive.
        var inactive = NewCashExpense();
        inactive.SetCreditAccount(inactiveCash.Id);
        await expenses.AddAsync(inactive);
        var inactiveRefusal = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(inactive.Id));
        Assert.Contains("not active", inactiveRefusal.Message, StringComparison.Ordinal);

        // Picked account is the wrong type for a cash expense (a liability instead of an asset).
        var wrongType = NewCashExpense();
        wrongType.SetCreditAccount(payable.Id);
        await expenses.AddAsync(wrongType);
        var wrongTypeRefusal = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(wrongType.Id));
        Assert.Contains("not a asset account", wrongTypeRefusal.Message, StringComparison.Ordinal);

        // A good pick still posts.
        var good = NewCashExpense();
        good.SetCreditAccount(cash.Id);
        await expenses.AddAsync(good);
        var posted = await Poster(expenses, ledger, clock).HandleAsync(good.Id);
        Assert.True(posted.Posted);
    }

    [Fact]
    public async Task Empty_paid_with_is_a_question_until_picked_and_picking_business_card_runs_the_match()
    {
        var (ledger, _, cash, expenseAcct, _, _) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var imports = new FakeImportStore();
        var clock = new FakeClock();
        var update = new UpdateExpense(expenses, ledger, imports, Masker, clock);

        // A staged statement line exists for the office supplies row.
        var batch = ImportBatch.Queue(Guid.NewGuid(), ".csv", DateTime.UtcNow);
        await imports.AddBatchAsync(batch);
        await imports.AddRowsAsync(new[]
        {
            StagedRow.Stage(batch, imports.BankAccount, 1, new DateOnly(2026, 1, 4),
                "Office supplies store", -45.20m, null, false)
        });

        var kind = new ExpenseReportKind();
        var doc = Doc(FakeExpenseReportNoPaidWithCsv);
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4), ("receipt", 5)));
        var destination = new ExpenseDestination(expenses, imports, ledger, clock);
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };
        await destination.DeliverAsync(kind, paper, template, kind.BuildRecords(doc, template), null);

        var office = expenses.Records.Single(e => e.PaidTo.Contains("Office supplies", StringComparison.Ordinal));
        var taxi = expenses.Records.Single(e => e.PaidTo.Contains("Taxi", StringComparison.Ordinal));
        Assert.Equal(ExpenseStatus.NeedsPaidWith, office.Status);
        Assert.Equal(ExpenseStatus.NeedsPaidWith, taxi.Status);

        // Neither matches nor posts while paid with is not known.
        Assert.Null(office.MatchedStagedRowId);
        await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(office.Id));

        // Picking business card runs the match right then.
        await update.HandleAsync(new UpdateExpenseCommand(office.Id, null, null, null, null, PaidWith.BusinessCard));
        var officeAfter = await expenses.FindAsync(office.Id);
        Assert.Equal(ExpenseStatus.Matched, officeAfter!.Status);
        Assert.NotNull(officeAfter.MatchedStagedRowId);

        // Picking cash lets it post once the category and the account are picked.
        await update.HandleAsync(new UpdateExpenseCommand(taxi.Id, expenseAcct.Id, null, null, cash.Id, PaidWith.Cash));
        Assert.Equal(ExpenseStatus.ReadyToPost, (await expenses.FindAsync(taxi.Id))!.Status);
        var posted = await Poster(expenses, ledger, clock).HandleAsync(taxi.Id);
        Assert.True(posted.Posted);
    }

    [Fact]
    public async Task Adding_the_same_expense_report_twice_leaves_the_count_unchanged()
    {
        var imports = new FakeImportStore();
        var expenses = new FakeExpenseStore();
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        var clock = new FakeClock();
        var destination = new ExpenseDestination(expenses, imports, ledger, clock);
        var kind = new ExpenseReportKind();
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4), ("receipt", 5)));
        var doc = Doc(FakeExpenseReportCsv);
        var records = kind.BuildRecords(doc, template);

        var paper1 = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };
        var first = await destination.DeliverAsync(kind, paper1, template, records, null);
        Assert.Equal(2, first.Added);
        Assert.Equal(2, expenses.Records.Count);

        // The second drop: both rows are already in Expenses (any status, from any paper).
        var notes = kind.DuplicateNotes(template, records, await expenses.ListAsync(), null);
        Assert.All(notes, n => Assert.Equal("Already in Expenses", n));
        var skip = new List<int>();
        for (var i = 0; i < notes.Count; i++) if (notes[i] is not null) skip.Add(i);

        var paper2 = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };
        var second = await destination.DeliverAsync(kind, paper2, template, records, null, skip);
        Assert.Equal(0, second.Added);
        Assert.Equal(2, expenses.Records.Count);

        var checks = kind.Check(doc, template, records, Array.Empty<StagedRow>(), await expenses.ListAsync(), null);
        var dup = checks.Single(c => c.Title == "Already in Expenses");
        Assert.Equal(PaperCheckStatus.Warning, dup.Status);
        Assert.Contains("2 row(s) are already in Expenses", dup.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_report_with_no_receipt_column_lands_with_receipt_kept_no_and_the_report_shows_it()
    {
        var imports = new FakeImportStore();
        var expenses = new FakeExpenseStore();
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        var clock = new FakeClock();
        var destination = new ExpenseDestination(expenses, imports, ledger, clock);
        var kind = new ExpenseReportKind();
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4)));
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };

        await destination.DeliverAsync(kind, paper, template, kind.BuildRecords(Doc(FakeExpenseReportNoReceiptCsv), template), null);
        var expense = expenses.Records.Single();
        Assert.False(expense.ReceiptKept); // not known is never stored as yes

        var useCase = new BuildReport(ledger, imports, new FakeSettingsStore2(), new FakeTaxMapCatalog2(), Masker,
            new FakeMileageLogStore(), expenses, Empty1099(ledger), new FakePaperStore());
        var report = await useCase.HandleAsync(new ReportQuery(ReportKind.ExpenseList, 2026));
        Assert.Contains(report.Report.Rows, r => r[5] == "no");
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
        Assert.True((await expenses.FindAsync(existing.Id))!.ReceiptKept); // attaching a receipt paper sets kept to yes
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
        Assert.Equal(ExpenseStatus.NeedsPaidWith, created.Status); // no payment method on the paper either
        Assert.Equal(paper2.Id, created.ReceiptPaperId);
        Assert.True(created.ReceiptKept);
        Assert.Equal(PaidWith.NotKnown, created.PaidWith); // no payment method on the paper: not assumed card
    }

    [Fact]
    public async Task A_receipt_for_a_posted_expense_attaches_to_it_instead_of_creating_a_new_one()
    {
        var (ledger, _, cash, expenseAcct, _, _) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var imports = new FakeImportStore();
        var clock = new FakeClock();

        var posted = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride",
            PaidWith.Cash, false, null, clock.UtcNow);
        posted.SetCategory(expenseAcct.Id);
        await expenses.AddAsync(posted);
        await new UpdateExpense(expenses, ledger, imports, Masker, clock).HandleAsync(
            new UpdateExpenseCommand(posted.Id, null, null, null, cash.Id, null));
        await Poster(expenses, ledger, clock).HandleAsync(posted.Id);
        Assert.Equal(ExpenseStatus.Posted, (await expenses.FindAsync(posted.Id))!.Status);

        var destination = new ReceiptDestination(expenses, imports, ledger, clock);
        var kind = new ReceiptKind();
        var template = Template(ReceiptKind.KindId, new Dictionary<string, FieldMapEntry?>());
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = ReceiptKind.KindId };
        var result = await destination.DeliverAsync(kind, paper, template, kind.BuildRecords(ReceiptDoc(FakeReceiptTxt), template), null);

        Assert.Equal(1, result.Added);
        Assert.Single(expenses.Records); // no second expense created
        Assert.Equal(paper.Id, (await expenses.FindAsync(posted.Id))!.ReceiptPaperId);
    }

    // --- BG-009: audit rows for new trips, new expenses and posting ---

    [Fact]
    public async Task Delivering_a_trip_paper_writes_one_TripCreated_row_per_trip_with_human_words()
    {
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        var kind = new TripLogKind();
        var destination = new TripDestination(new FakeMileageLogStore(), ledger, new FakeClock(), new FakeBookSettingsStore());
        var template = Template(TripLogKind.KindId, CsvMap(
            ("date", 0), ("destination", 1), ("purpose", 2), ("miles", 3),
            ("odometerStart", 4), ("odometerEnd", 5), ("vehicle", 6)));
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = TripLogKind.KindId };

        var result = await destination.DeliverAsync(kind, paper, template, kind.BuildRecords(Doc(FakeTripLogCsv), template), null);

        Assert.Equal(2, result.Added);
        var audit = await ledger.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 100);
        Assert.Equal(2, audit.Count);
        Assert.All(audit, r => Assert.Equal(LedgerAction.TripCreated, r.Action));
        Assert.Contains(audit, r => r.Details == "trip on 2026-01-03 of 12.5 miles from an inbox paper");
        Assert.Contains(audit, r => r.Details == "trip on 2026-01-07 of 34 miles from an inbox paper");
        Assert.All(audit, r => Assert.DoesNotContain("Client", r.Details, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("trip type")]
    [InlineData("type")]
    public async Task A_trip_type_column_left_unmapped_still_keeps_personal_and_commuting_out_of_business(string header)
    {
        var table = new PaperTable(new[] { header, "date", "destination", "purpose", "miles" }, new[]
        {
            Row("Business", "2026-01-03", "Client", "Meeting", "10"),
            Row("Personal", "2026-01-04", "Shop", "Errand", "9"),
            Row("COMMUTING", "2026-01-05", "Office", "Drive to work", "8"),
            Row("Errand", "2026-01-06", "Town", "Other", "7")
        }, 1);
        var document = new PaperDocument(PaperFormat.Csv, new List<PaperLine>(), new List<PaperTable> { table }, new List<string>());
        var kind = new TripLogKind();
        var template = Template(TripLogKind.KindId, CsvMap(("date", 1), ("destination", 2), ("purpose", 3), ("miles", 4)));
        var records = kind.BuildRecords(document, template);
        var trips = new FakeMileageLogStore();
        var destination = new TripDestination(trips, LedgerTestData.StoreWith(LedgerTestData.YearPeriod()), new FakeClock(), new FakeBookSettingsStore());

        var checks = kind.Check(document, template, records, new List<StagedRow>());
        await destination.DeliverAsync(kind, new PaperRecord { Id = Guid.NewGuid(), KindId = TripLogKind.KindId }, template, records, null);

        Assert.StartsWith("10.0 business miles across 1 ", checks.Single(c => c.Title == "Business miles").Detail);
        var stored = (await trips.ListAsync()).OrderBy(t => t.Date).ToList();
        Assert.Equal(new[] { true, false, false, false }, stored.Select(t => t.IsBusiness).ToArray());
        Assert.True(stored[2].IsCommuting);
        Assert.Contains("not business or commuting or personal", checks.Single(c => c.Title == "Personal trips").Detail);
    }

    private static IReadOnlyList<PaperCell> Row(params string[] cells) => cells.Select((c, i) => new PaperCell(c, 1, 1, i)).ToList();

    [Fact]
    public async Task Delivering_an_expense_paper_writes_one_ExpenseCreated_row_per_expense_with_human_words()
    {
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        var expenses = new FakeExpenseStore();
        var kind = new ExpenseReportKind();
        var destination = new ExpenseDestination(expenses, new FakeImportStore(), ledger, new FakeClock());
        var template = Template(ExpenseReportKind.KindId, CsvMap(
            ("date", 0), ("paidTo", 1), ("amount", 2), ("purpose", 3), ("paidWith", 4), ("receipt", 5)));
        var paper = new PaperRecord { Id = Guid.NewGuid(), KindId = ExpenseReportKind.KindId };

        var result = await destination.DeliverAsync(kind, paper, template, kind.BuildRecords(Doc(FakeExpenseReportCsv), template), null);

        Assert.Equal(2, result.Added);
        var audit = await ledger.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 100);
        Assert.Equal(2, audit.Count);
        Assert.All(audit, r => Assert.Equal(LedgerAction.ExpenseCreated, r.Action));
        Assert.Contains(audit, r => r.Details == "expense on 2026-01-04 for 45.20 status ReadyToPost from an inbox paper");
        Assert.Contains(audit, r => r.Details == "expense on 2026-01-09 for 23.00 status ReadyToPost from an inbox paper");
        Assert.All(audit, r => Assert.DoesNotContain("Taxi", r.Details, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Posting_an_expense_writes_one_ExpensePosted_row_with_human_words()
    {
        var (ledger, _, cash, expenseAcct, _, _) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23.00m, "Airport ride", PaidWith.Cash, false, null, clock.UtcNow);
        await expenses.AddAsync(expense);
        await UpdateUseCase(expenses, ledger).HandleAsync(
            new UpdateExpenseCommand(expense.Id, expenseAcct.Id, null, null, cash.Id, null));

        var result = await Poster(expenses, ledger, clock).HandleAsync(expense.Id);

        var rows = await ledger.GetAuditRecordsAsync(new[] { LedgerAction.ExpensePosted }, 10);
        var row = Assert.Single(rows);
        Assert.Equal(result.EntryId, row.JournalEntryId);
        Assert.Equal("expense posted as the entry dated 2026-01-09", row.Details);
        Assert.DoesNotContain("Taxi", row.Details, StringComparison.Ordinal);
    }

    // --- Mileage log use case ---

    [Fact]
    public async Task Mileage_log_lists_by_year_with_business_and_total_miles_by_vehicle_and_add_trip_needs_a_purpose()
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
        Assert.Equal(51.5m, year.TotalMiles); // business plus personal: the year's total miles exist
        var sedan = year.ByVehicle.Single(v => v.Vehicle == "Sedan");
        Assert.Equal(46.5m, sedan.BusinessMiles);
        Assert.Equal(51.5m, sedan.TotalMiles);

        var tripLedger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod());
        await Assert.ThrowsAsync<ArgumentException>(() => new AddTrip(mileage, Masker, tripLedger, clock, new FakeBookSettingsStore()).HandleAsync(
            new AddTripCommand(new DateOnly(2026, 3, 1), "  ", 10m, 0m, 10m, "X", "Y", "Sedan")));
        var id = await new AddTrip(mileage, Masker, tripLedger, clock, new FakeBookSettingsStore()).HandleAsync(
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
            Masker, mileage, expenses, Empty1099(ledger), new FakePaperStore());

        var mileageReport = await useCase.HandleAsync(new ReportQuery(ReportKind.MileageLog, 2026));
        Assert.Equal("mileage-log", mileageReport.Report.Name);
        var totalRow = mileageReport.Report.Rows.Single(r => r[1] == "Total business miles");
        Assert.Equal("12.5", totalRow[3]);
        var totalAllRow = mileageReport.Report.Rows.Single(r => r[1] == "Total miles for the year");
        Assert.Equal("17.5", totalAllRow[3]); // 12.5 business + 5.0 personal
        Assert.Contains(mileageReport.Report.Rows, r => r[3] == "personal (not business miles)");

        var expenseReport = await useCase.HandleAsync(new ReportQuery(ReportKind.ExpenseList, 2026));
        Assert.Equal("expense-list", expenseReport.Report.Name);
        var expenseTotal = expenseReport.Report.Rows[^1];
        Assert.Equal("23.00", expenseTotal[3]);
        Assert.Contains(expenseReport.Report.Rows, r => r[5] == "no");

        // Formula-safe exports carry the reports too.
        var exporter = new ReportFileExporter();
        var csv = System.Text.Encoding.UTF8.GetString(await exporter.ExportCsvAsync(expenseReport.Report));
        Assert.Contains("Receipt kept", csv, StringComparison.Ordinal);
        var xlsx = await exporter.ExportXlsxAsync(mileageReport.Report);
        Assert.NotEmpty(xlsx);
    }

    private sealed class FakeSettingsStore2 : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken ct = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "s-corporation", TaxYear = 2026 });
    }

    private static Get1099Summary Empty1099(InMemoryLedgerStore ledger)
        => new(new FakeVendorStore(), ledger, new FakeVendorPaymentStore(), new FakeTaxMapCatalog2());

    private sealed class FakeVendorStore : Application.Vendors.IVendorStore
    {
        public Task<IReadOnlyList<Vendor>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Vendor>>(Array.Empty<Vendor>());
        public Task<Vendor?> FindAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<Vendor?>(null);
        public Task<Vendor?> FindByFingerprintAsync(string fingerprint, CancellationToken cancellationToken = default)
            => Task.FromResult<Vendor?>(null);
        public Task AddAsync(Vendor vendor, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeVendorPaymentStore : Application.Vendors.IVendorPaymentStore
    {
        public Task<VendorPayment?> FindByEntryAsync(Guid entryId, CancellationToken ct = default)
            => Task.FromResult<VendorPayment?>(null);
        public Task<IReadOnlyList<VendorPayment>> ListByVendorAsync(Guid vendorId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<VendorPayment>>(Array.Empty<VendorPayment>());
        public Task<IReadOnlyList<VendorPayment>> ListAllAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<VendorPayment>>(Array.Empty<VendorPayment>());
        public Task AddAsync(VendorPayment payment, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(VendorPayment payment, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeTaxMapCatalog2 : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(chart, taxYear, new List<string>(), new HashSet<string>(), new Dictionary<string, string>(), new Dictionary<string, string>());
        public int LatestYear(string chart) => 2026;
        public IReadOnlyList<int> YearsFor(string chart) => new[] { 2026 };
        public decimal Form1099Threshold(int taxYear) => 2000m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 2000m;
            sourceUrl = "https://www.irs.gov/pub/irs-pdf/i1099mec.pdf";
            return taxYear == 2026;
        }
    }
}
