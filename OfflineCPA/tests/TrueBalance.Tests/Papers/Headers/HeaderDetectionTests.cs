using Application.Papers;
using Application.Papers.Headers;
using Application.Papers.Model;
using Domain.Enums;

namespace TrueBalance.Tests.Papers.Headers;

/// <summary>
/// BG-213, BG-214 and BG-217 at the level the decisions were made: one vocabulary, one detector,
/// one fingerprint rule. No file and no host, so the rules can be read off the test.
/// </summary>
public sealed class HeaderDetectionTests
{
    private static bool ReadsAsValue(string cell)
        => cell.Contains('/') || cell.Contains('-') || decimal.TryParse(cell, out _);

    private static IReadOnlyList<HeaderCandidate> Rows(params string[][] rows)
        => rows.Select((cells, index) => new HeaderCandidate(cells, index + 1)).ToList();

    [Theory]
    [InlineData("Pretend Bank of Nowhere")]
    [InlineData("Pretend Credit Union")]
    public void A_bank_name_on_the_first_line_loses_to_the_real_header_below_it(string title)
    {
        var detection = HeaderDetector.Detect(Rows(
            title.Split(' '),
            new[] { "Statement period", "January" },
            new[] { "Date", "Description", "Amount", "Balance" }),
            ReadsAsValue, HeaderDetectionLimits.Default);

        Assert.Equal(new[] { "Date", "Description", "Amount", "Balance" }, detection.Labels);
    }

    [Fact]
    public void The_detector_picks_the_header_under_a_preamble_and_reports_where_it_is()
    {
        // BG-213: a real bank export starts with a title, an account line and a statement period.
        var detection = HeaderDetector.Detect(Rows(
            new[] { "FAKE BANK - STATEMENT OF ACCOUNT" },
            new[] { "Account: Checking" },
            new[] { "Statement period: Jan 1 2026 to Jan 31 2026" },
            new[] { "Date", "Description", "Amount" },
            new[] { "01/03/2026", "FAKE COFFEE CO", "-4.50" }),
            ReadsAsValue, HeaderDetectionLimits.Default);

        Assert.True(detection.Found);
        Assert.Equal(4, detection.SourceRow);
        Assert.Equal(new[] { "Date", "Description", "Amount" }, detection.Labels);
    }

    [Fact]
    public void A_row_of_values_is_never_a_header_and_an_unknown_label_row_below_the_first_is_not_either()
    {
        // A preamble the vocabulary has never seen must not win over a real header further down.
        var detection = HeaderDetector.Detect(Rows(
            new[] { "2026-01-02", "FAKE COFFEE CO", "-4.50" },
            new[] { "Zorblax", "Quux", "Wibble" },
            new[] { "Date", "Description", "Amount" }),
            ReadsAsValue, HeaderDetectionLimits.Default);

        Assert.True(detection.Found);
        Assert.Equal(3, detection.SourceRow);
    }

    [Fact]
    public void Nothing_that_reads_as_a_header_answers_none_and_the_reader_names_the_columns()
    {
        var detection = HeaderDetector.Detect(Rows(
            new[] { "2026-01-02", "FAKE COFFEE CO", "-4.50" },
            new[] { "2026-01-03", "FAKE PAYROLL", "1200.00" }),
            ReadsAsValue, HeaderDetectionLimits.Default);

        Assert.False(detection.Found);
        Assert.Empty(detection.Labels);
        Assert.Equal(new[] { "Column 1", "Column 2", "Column 3" }, HeaderDetector.ColumnLabels(3));
    }

    [Fact]
    public void The_plural_headers_of_a_statement_resolve_to_their_singular_words()
    {
        // BG-217: the words are stored singular and the tokenizer folds one trailing "s", so every
        // consumer of the vocabulary agrees without a second list.
        Assert.True(HeaderVocabulary.MatchesField("Withdrawals", "debit"));
        Assert.True(HeaderVocabulary.MatchesField("Deposits", "credit"));
        Assert.True(HeaderVocabulary.MatchesField("Charges", "debit"));
        Assert.True(HeaderVocabulary.MatchesField("Payments", "credit"));
        Assert.True(HeaderVocabulary.MatchesField("Posting Date", "date"));
        Assert.True(HeaderVocabulary.MatchesField("Trans. Date", "date"));
        Assert.True(HeaderVocabulary.MatchesField("Details", "description"));
        Assert.False(HeaderVocabulary.MatchesField("Balance", "amount"));
        Assert.False(HeaderVocabulary.MatchesField("Column 1", "date"));
    }

    [Fact]
    public void A_header_row_in_the_first_row_hashes_exactly_as_it_did_before()
    {
        // The regression the saved templates depend on: the same labels, the same fingerprint, so an
        // existing template in the field still matches its papers after this change.
        var detected = new PaperTable(new[] { "Date", "Description", "Amount" },
            Array.Empty<IReadOnlyList<PaperCell>>(), 1);
        var carried = new PaperTable(new[] { "Date", "Description", "Amount" },
            Array.Empty<IReadOnlyList<PaperCell>>(), 1) { HeadersDetected = true };

        Assert.Equal(PapersFingerprint.Compute(PaperFormat.Csv, new[] { "Date", "Description", "Amount" }),
            PapersFingerprint.Compute(PaperFormat.Csv, detected));
        Assert.Equal(PapersFingerprint.Compute(PaperFormat.Csv, detected),
            PapersFingerprint.Compute(PaperFormat.Csv, carried));

        // A stated shape and a made-up one never collide, and two widths of the same format differ.
        var numbered = new PaperTable(new[] { "Column 1", "Column 2", "Column 3" },
            Array.Empty<IReadOnlyList<PaperCell>>(), 1) { HeadersDetected = false };
        Assert.NotEqual(PapersFingerprint.Compute(PaperFormat.Csv, detected),
            PapersFingerprint.Compute(PaperFormat.Csv, numbered));
        Assert.Equal(PapersFingerprint.ComputeHeaderless(PaperFormat.Csv, 3),
            PapersFingerprint.Compute(PaperFormat.Csv, numbered));
        Assert.NotEqual(PapersFingerprint.ComputeHeaderless(PaperFormat.Csv, 3),
            PapersFingerprint.ComputeHeaderless(PaperFormat.Csv, 4));
    }
}
