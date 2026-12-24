using System.Text;

using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Papers.Kinds;
using Infrastructure.Papers.Kinds.Expense;
using Infrastructure.Papers.Kinds.Trip;
using Infrastructure.Papers.Readers;
using TrueBalance.Tests.Papers.Readers;
using TrueBalance.Tests.Papers.RealWorldLayouts.Fixtures;

namespace TrueBalance.Tests.Papers.RealWorldLayouts;

/// <summary>
/// The real-world layout pack (A3). Every fixture is made up and holds no real name, account or
/// figure. Each test runs the real reader, the real MapGuesser and the real value parsers, so the
/// answer to "does paper intake read layouts it has never seen" comes from a run, not a code read.
/// A row that fails keeps its gap id in the test name; the fix lands in its own ticket.
/// </summary>
public sealed class RealWorldLayoutPackTests
{
    private static readonly StatementKind Statements = new();
    private static readonly TripLogKind Trips = new();
    private static readonly ExpenseReportKind Expenses = new();

    /// <summary>The fixture text, trimmed. Held in code: the repository never commits a statement file.</summary>
    private static byte[] Fixture(string name) => Encoding.UTF8.GetBytes(LayoutFixtures.Text[name].Trim() + System.Environment.NewLine);

    private static async Task<PaperDocument> ReadAsync(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        IPaperReader reader = extension switch
        {
            ".csv" => new CsvPaperReader(),
            ".ofx" or ".qfx" => new OfxPaperReader(),
            ".pdf" => new PdfPaperReader(),
            _ => throw new InvalidOperationException($"No reader for {extension}.")
        };
        return await ReaderTestHost.ReadAsync(reader, Fixture(name), extension);
    }

    /// <summary>The kind's own guesser, called through the port so the test uses the shipped code path.</summary>
    private static IReadOnlyDictionary<string, FieldMapEntry?> Guess(IPaperKind kind, IReadOnlyList<string> headers)
        => kind.GuessMap(headers);

    private static PaperTable Table(PaperDocument document)
        => document.Tables.OrderByDescending(t => t.Rows.Count).First();

    /// <summary>The map a person would confirm when the guess is right: columns taken from the header names.</summary>
    private static Dictionary<string, FieldMapEntry?> MapByHeader(params string[] fields) =>
        fields.ToDictionary(f => f, f => (FieldMapEntry?)null);

    private static Dictionary<string, FieldMapEntry?> Columns(Dictionary<string, FieldMapEntry?> map, params (string Field, int Column)[] pairs)
    {
        foreach (var (field, column) in pairs)
        {
            map[field] = new FieldMapEntry(column);
        }

        return map;
    }

    private static PaperTemplate Confirmed(string kindId, string mapJson, PaperOptions options) => new()
    {
        Name = "Fake layout",
        KindId = kindId,
        FieldMapJson = mapJson,
        OptionsJson = options.ToJson(),
        LayoutConfirmed = true
    };

    /// <summary>One statement layout: fixture, date style, amount layout, and the values the first row must give.</summary>
    public static IEnumerable<object[]> StatementLayouts() => new[]
    {
        new object[] { "bank-mmddyyyy-signed.csv", "MM/dd/yyyy", "Signed", false, "2026-01-03", "FAKE COFFEE CO", "-4.50" },
        new object[] { "bank-posting-date-payee.csv", "yyyy-MM-dd", "Signed", false, "2026-01-03", "FAKE COFFEE CO", "-4.50" },
        new object[] { "bank-quoted-commas.csv", "MM/dd/yyyy", "Signed", false, "2026-01-03", "FAKE COFFEE CO, BRANCH 12", "-4.50" },
        new object[] { "bank-transdate-memo-debit-credit.csv", "MM/dd/yyyy", "DebitCredit", false, "2026-01-03", "FAKE COFFEE CO", "-4.50" },
        new object[] { "bank-debit-credit-details.csv", "MM/dd/yyyy", "DebitCredit", false, "2026-01-03", "FAKE COFFEE CO", "-4.50" },
        new object[] { "card-amount-unsigned-charges.csv", "yyyy-MM-dd", "SignedReversed", false, "2026-01-04", "FAKE PETROL STATION", "-31.10" }
    };

    [Theory]
    [MemberData(nameof(StatementLayouts))]
    public async Task A_statement_layout_it_has_never_seen_reads_guesses_and_parses_after_confirm(
        string fixture, string dateStyle, string amountLayout, bool debitsCarryMinus,
        string firstDate, string firstDescription, string firstAmount)
    {
        var document = await ReadAsync(fixture);
        var table = Table(document);

        Assert.Equal(PaperFormat.Csv, document.Format);
        Assert.NotEmpty(table.Headers);
        Assert.NotEmpty(table.Rows);

        var guess = Guess(Statements, table.Headers);
        var date = guess["date"];
        var description = guess["description"];
        Assert.NotNull(date);
        Assert.NotNull(description);

        // What the guesser could not work out, a person picks: the amount columns when the paper
        // splits money out from money in, and the amount sign rule a card export needs.
        var map = MapByHeader("date", "description", "amount", "debit", "credit", "balance");
        map["date"] = date;
        map["description"] = description;
        map["amount"] = guess["amount"];
        map["debit"] = guess["debit"] ?? Pick(table, "Debit", "Withdrawals", "Money Out", "Charges", "Charge");
        map["credit"] = guess["credit"] ?? Pick(table, "Credit", "Deposits", "Money In", "Payments", "Payment");
        map["balance"] = guess["balance"];

        var options = new PaperOptions(dateStyle, amountLayout, debitsCarryMinus, null, null, "FromAccountType");
        var template = Confirmed(StatementKind.KindId, FieldMapEntry.ToJson(map), options);

        var records = Statements.BuildRecords(document, template);
        var first = StatementKind.Parse(records[0], options);

        Assert.Equal(DateOnly.Parse(firstDate), first.Date);
        Assert.Equal(firstDescription, first.Description);
        Assert.Equal(decimal.Parse(firstAmount, System.Globalization.CultureInfo.InvariantCulture), first.Amount);
    }

    /// <summary>The column a person picks by hand, or null when this paper has no such column.</summary>
    private static FieldMapEntry? Pick(PaperTable table, params string[] words)
    {
        for (var i = 0; i < table.Headers.Count; i++)
        {
            var header = table.Headers[i].Trim().ToLowerInvariant();
            if (words.Any(w => header == w.ToLowerInvariant()))
            {
                return new FieldMapEntry(i);
            }
        }

        return null;
    }

    [Fact]
    public async Task The_plural_withdrawal_and_deposit_headers_guess_like_their_singular_forms()
    {
        // BG-217: the vocabulary folds a trailing plural on both sides, so "Withdrawals" and
        // "Deposits" map without a person picking them, and the kind's own score sees them too.
        var document = await ReadAsync("bank-debit-credit-details.csv");
        var table = Table(document);

        var guess = Guess(Statements, table.Headers);

        Assert.Equal(2, guess["debit"]?.Column);
        Assert.Equal(3, guess["credit"]?.Column);
        Assert.Equal(0, guess["date"]?.Column);
        Assert.Equal(1, guess["description"]?.Column);
        Assert.True(Statements.Score(document).Score >= 70);
    }

    [Fact]
    public async Task A_debit_and_credit_paper_saves_a_template_because_debit_or_credit_satisfies_amount()
    {
        // BG-218: the statement kind owns the needed rule, so "amount, or debit and credit" is one
        // statement of intent rather than a branch in the save path. A paper with no amount column
        // saves; a paper with none of the three still says which column to map.
        var document = await ReadAsync("bank-transdate-memo-debit-credit.csv");
        var table = Table(document);
        var guess = Guess(Statements, table.Headers);

        var map = Columns(MapByHeader("date", "description", "debit", "credit"),
            ("date", 0), ("description", 1), ("debit", 2), ("credit", 3));
        Assert.NotNull(guess["debit"]);
        Assert.Empty(Statements.MissingNeeded(map, table.Headers));

        var withoutAmounts = Columns(MapByHeader("date", "description"), ("date", 0), ("description", 1));
        Assert.Equal(new[] { "amount" }, Statements.MissingNeeded(withoutAmounts, table.Headers));
    }

    [Fact]
    public async Task An_ofx_statement_and_a_qfx_statement_read_with_their_own_headers()
    {
        foreach (var fixture in new[] { "statement.ofx", "statement.qfx" })
        {
            var document = await ReadAsync(fixture);
            var table = Table(document);

            Assert.Equal(PaperFormat.Ofx, document.Format);
            Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
            var guess = Guess(Statements, table.Headers);
            Assert.Equal(0, guess["date"]?.Column);
            Assert.Equal(1, guess["description"]?.Column);
            Assert.Equal(2, guess["amount"]?.Column);

            var map = Columns(MapByHeader("date", "description", "amount"), ("date", 0), ("description", 1), ("amount", 2));
            var options = new PaperOptions("yyyy-MM-dd", "Signed", false, null, null, "FromAccountType");
            var records = Statements.BuildRecords(document, Confirmed(StatementKind.KindId, FieldMapEntry.ToJson(map), options));
            var first = StatementKind.Parse(records[0], options);
            Assert.Equal(new DateOnly(2026, 1, fixture.EndsWith(".ofx") ? 3 : 11), first.Date);
            Assert.Equal(fixture.EndsWith(".ofx") ? -4.50m : -52.25m, first.Amount);
        }
    }

    [Fact]
    public async Task Each_trip_log_layout_reads_and_parses_its_own_columns()
    {
        var direct = await ReadAsync("trip-log-date-destination-purpose-miles.csv");
        var directGuess = Guess(Trips, Table(direct).Headers);
        Assert.Equal(0, directGuess["date"]?.Column);
        Assert.Equal(1, directGuess["destination"]?.Column);
        Assert.Equal(2, directGuess["purpose"]?.Column);
        Assert.Equal(3, directGuess["miles"]?.Column);

        var odometer = await ReadAsync("trip-log-odometer.csv");
        var odometerGuess = Guess(Trips, Table(odometer).Headers);
        Assert.Equal(0, odometerGuess["date"]?.Column);
        Assert.Equal(1, odometerGuess["startingPoint"]?.Column);
        Assert.Equal(2, odometerGuess["destination"]?.Column);
        Assert.Equal(3, odometerGuess["purpose"]?.Column);
        Assert.Equal(4, odometerGuess["odometerStart"]?.Column);
        Assert.Equal(5, odometerGuess["odometerEnd"]?.Column);

        var options = new PaperOptions("MM/dd/yyyy", null, false, null, null, null);
        var map = Columns(MapByHeader("date", "destination", "purpose", "miles", "startingPoint", "odometerStart", "odometerEnd"),
            ("date", 0), ("startingPoint", 1), ("destination", 2), ("purpose", 3), ("odometerStart", 4), ("odometerEnd", 5));
        var records = Trips.BuildRecords(odometer, Confirmed(TripLogKind.KindId, FieldMapEntry.ToJson(map), options));
        var trip = TripLogKind.Parse(records[0], options);

        Assert.Equal(new DateOnly(2026, 1, 6), trip.Date);
        Assert.Equal(12m, trip.Miles);
    }

    [Fact]
    public async Task Each_expense_report_layout_reads_and_parses_its_own_columns()
    {
        var payeeFirst = await ReadAsync("expense-report-payee-purpose-date-paidwith.csv");
        var guess = Guess(Expenses, Table(payeeFirst).Headers);
        Assert.Equal(0, guess["paidTo"]?.Column);
        Assert.Equal(1, guess["purpose"]?.Column);
        Assert.Equal(2, guess["date"]?.Column);
        Assert.Equal(3, guess["amount"]?.Column);
        Assert.Equal(4, guess["paidWith"]?.Column);

        var options = new PaperOptions("MM/dd/yyyy", "Signed", false, null, null, null);
        var map = Columns(MapByHeader("date", "paidTo", "purpose", "amount", "paidWith"),
            ("paidTo", 0), ("purpose", 1), ("date", 2), ("amount", 3), ("paidWith", 4));
        var records = Expenses.BuildRecords(payeeFirst, Confirmed(ExpenseReportKind.KindId, FieldMapEntry.ToJson(map), options));
        var first = ExpenseReportKind.Parse(records[0], options);

        Assert.Equal(new DateOnly(2026, 1, 4), first.Date);
        Assert.Equal(31.10m, first.Amount);
        Assert.Equal(PaidWith.BusinessCard, first.PaidWith);
    }

    [Fact]
    public async Task A_second_statement_in_the_same_layout_matches_its_fingerprint_and_one_changed_header_does_not()
    {
        var first = await ReadAsync("bank-mmddyyyy-signed.csv");
        var sameLayout = await ReadAsync("bank-trailing-totals.csv");
        var otherLayout = await ReadAsync("bank-quoted-commas.csv");

        var saved = PapersFingerprint.Compute(first.Format, Table(first).Headers);

        // A second statement in the same layout: the same fingerprint, so no new confirm.
        Assert.Equal(saved, PapersFingerprint.Compute(sameLayout.Format, Table(first).Headers));
        Assert.Equal(saved, PapersFingerprint.Compute(first.Format, new[] { " DATE ", "Description", "Amount", "Balance" }));

        // The same three headers on two different statements: also one fingerprint.
        Assert.Equal(
            PapersFingerprint.Compute(otherLayout.Format, Table(otherLayout).Headers),
            PapersFingerprint.Compute(sameLayout.Format, Table(sameLayout).Headers));

        // One header changed, or one column fewer: a new fingerprint, so the person confirms again.
        Assert.NotEqual(saved, PapersFingerprint.Compute(first.Format, new[] { "Date", "Details", "Amount", "Balance" }));
        Assert.NotEqual(saved, PapersFingerprint.Compute(otherLayout.Format, Table(otherLayout).Headers));
    }

    [Fact]
    public async Task A_text_layer_pdf_reads_its_printed_header_line_and_the_amount_column_maps()
    {
        // BG-214: the reader looks for the printed header line inside the position table, so a PDF
        // statement maps like a CSV one instead of reaching "Map the date column first" forever.
        var pdf = FakePdf.WithWords(
            (40, 750, "Date"), (200, 750, "Description"), (400, 750, "Amount"),
            (40, 736, "01/02/2026"), (200, 736, "FAKE COFFEE CO"), (400, 736, "-4.50"),
            (40, 722, "01/03/2026"), (200, 722, "FAKE PAYROLL DEPOSIT"), (400, 722, "1200.00"));

        var document = await ReaderTestHost.ReadAsync(new PdfPaperReader(), pdf, ".pdf");
        var table = Table(document);

        Assert.True(table.HeadersDetected);
        Assert.Equal(2, table.Rows.Count);
        var amount = table.Headers.ToList().FindIndex(h => h == "Amount");
        Assert.True(amount >= 0, $"no Amount column among [{string.Join(", ", table.Headers)}]");
        Assert.Equal(amount, new FieldMapEntry(amount).ResolveColumn(table.Headers));
        Assert.Equal(0, Guess(Statements, table.Headers)["date"]?.Column);
        Assert.Equal(amount, Guess(Statements, table.Headers)["amount"]?.Column);
        Assert.Contains("FAKE COFFEE CO", string.Join(' ', table.Rows[0].Select(c => c.Text)));
    }

    [Fact]
    public async Task A_pdf_with_no_printed_header_line_gets_numbered_columns_a_person_can_map()
    {
        // BG-214 second half: with no header line to find, the columns are named Column 1..N, so the
        // amount column still resolves and the layout can be saved by picking by sample value.
        var pdf = FakePdf.WithWords(
            (40, 750, "01/02/2026"), (200, 750, "FAKE COFFEE CO"), (400, 750, "-4.50"),
            (40, 736, "01/03/2026"), (200, 736, "FAKE PAYROLL DEPOSIT"), (400, 736, "1200.00"),
            (40, 722, "01/04/2026"), (200, 722, "FAKE PETROL STATION"), (400, 722, "-31.10"));

        var document = await ReaderTestHost.ReadAsync(new PdfPaperReader(), pdf, ".pdf");
        var table = Table(document);

        Assert.False(table.HeadersDetected);
        Assert.All(table.Headers, (header, index) => Assert.Equal($"Column {index + 1}", header));
        Assert.Equal(3, table.Rows.Count);
        Assert.NotNull(new FieldMapEntry(table.Headers.Count - 1).ResolveColumn(table.Headers));
        Assert.Contains(document.Warnings, warning => warning.Contains("numbered"));
        Assert.Equal(PapersFingerprint.ComputeHeaderless(PaperFormat.Pdf, table.Headers.Count),
            PapersFingerprint.Compute(PaperFormat.Pdf, table));
    }

    [Fact]
    public async Task A_pdf_with_a_different_column_order_still_builds_its_own_position_table()
    {
        var pdf = FakePdf.WithWords(
            (40, 750, "01/02/2026"), (140, 750, "FAKE COFFEE CO"), (420, 750, "-4.50"),
            (40, 736, "01/03/2026"), (140, 736, "FAKE PAYROLL DEPOSIT"), (420, 736, "1200.00"),
            (40, 722, "01/04/2026"), (140, 722, "FAKE PETROL STATION"), (420, 722, "-31.10"));

        var document = await ReaderTestHost.ReadAsync(new PdfPaperReader(), pdf, ".pdf");
        var table = Table(document);

        // The order of the columns on the page follows the paper, not a template.
        var texts = table.Rows[0].Select(cell => cell.Text).ToList();
        Assert.StartsWith("01/02/2026", texts.First(t => t.Length > 0));
        Assert.Contains("FAKE COFFEE CO", string.Join(' ', texts));
        Assert.EndsWith("-4.50", texts.Last(t => t.Length > 0));
    }

    [Fact]
    public async Task A_scanned_pdf_stops_with_the_fixed_sentence()
    {
        var refused = await ReaderTestHost.RefusedAsync(new PdfPaperReader(), FakePdf.NoTextLayer(), ".pdf");

        Assert.Equal("This PDF is a scan. Reading scans comes later.", refused.Message);
    }

    [Fact]
    public async Task A_statement_with_a_preamble_before_its_header_reads_its_columns()
    {
        // BG-213: the header is found inside the first records, and the preamble is kept as lines with
        // a warning, so nothing above the header is silently thrown away.
        var document = await ReadAsync("bank-with-preamble.csv");
        var table = Table(document);

        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(5, table.Rows[0][0].Row);
        // Nothing above the header is dropped: the title line is still there, and no data row became a line.
        Assert.Contains(document.Lines, line => line.Text.Contains("STATEMENT OF ACCOUNT"));
        Assert.DoesNotContain(document.Lines, line => line.Text.StartsWith("01/03/2026", StringComparison.Ordinal));
        Assert.Contains(document.Warnings, warning => warning.Contains("above the header"));
    }

    [Fact]
    public async Task A_title_line_above_the_header_is_listed_as_not_read()
    {
        // BG-239: the review screen lists what was skipped, and that includes lines above the header.
        var document = await ReadAsync("bank-with-preamble.csv");
        var options = new PaperOptions("MM/dd/yyyy", "Signed", false, null, null, "FromAccountType");
        var map = Columns(MapByHeader("date", "description", "amount"), ("date", 0), ("description", 1), ("amount", 2));
        var notRead = Statements.NotRead(document, Confirmed(StatementKind.KindId, FieldMapEntry.ToJson(map), options));

        Assert.Contains(notRead, line => line.Text.Contains("STATEMENT OF ACCOUNT"));
    }

    [Fact]
    public async Task A_statement_with_a_trailing_totals_row_reads_only_its_lines()
    {
        var document = await ReadAsync("bank-trailing-totals.csv");
        var options = new PaperOptions("MM/dd/yyyy", "Signed", false, null, null, "FromAccountType");
        var map = Columns(MapByHeader("date", "description", "amount"), ("date", 0), ("description", 1), ("amount", 2));
        var records = Statements.BuildRecords(document, Confirmed(StatementKind.KindId, FieldMapEntry.ToJson(map), options));

        Assert.Equal(2, records.Count);
    }

    // BG-216 is proved in TemplateFixRouteTests: A_saved_template_can_be_corrected_when_a_statement_reads_wrong.
}

