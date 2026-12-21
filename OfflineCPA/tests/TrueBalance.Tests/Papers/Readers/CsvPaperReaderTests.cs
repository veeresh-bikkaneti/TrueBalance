using System.Text;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Enums;
using Infrastructure.Papers.Readers;

namespace TrueBalance.Tests.Papers.Readers;

public class CsvPaperReaderTests
{
    private readonly CsvPaperReader _reader = new();

    [Fact]
    public void Supports_csv_only()
    {
        Assert.True(_reader.SupportsExtension(".csv"));
        Assert.False(_reader.SupportsExtension(".txt"));
    }

    [Fact]
    public async Task One_table_with_the_header_row_detected_and_quoting_kept()
    {
        const string csv = "Date,Description,Amount\n2026-01-02,\"COFFEE, LARGE\",-4.50\n2026-01-03,PAY,1200.00\n";

        var document = await ReaderTestHost.ReadAsync(_reader, Encoding.UTF8.GetBytes(csv), ".csv");

        Assert.Equal(PaperFormat.Csv, document.Format);
        var table = Assert.Single(document.Tables);
        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("2026-01-02", table.Rows[0][0].Text);
        Assert.Equal("COFFEE, LARGE", table.Rows[0][1].Text);
        Assert.Equal("-4.50", table.Rows[0][2].Text);
        Assert.Equal(2, table.Rows[0][0].Row);
        Assert.Equal(1, table.Rows[0][1].Column);
        Assert.Equal("1200.00", table.Rows[1][2].Text);
        Assert.Equal(3, table.Rows[1][0].Row);
    }

    [Fact]
    public async Task A_first_row_of_values_is_not_a_header()
    {
        const string csv = "2026-01-02,COFFEE,-4.50\n2026-01-03,PAY,1200.00\n";

        var document = await ReaderTestHost.ReadAsync(_reader, Encoding.UTF8.GetBytes(csv), ".csv");

        // BG-214: no row reads as a header, so the columns are numbered instead of left unnamed.
        // The labels are the reader's own, never a value from the paper, and the fingerprint knows it.
        var table = Assert.Single(document.Tables);
        Assert.False(table.HeadersDetected);
        Assert.Equal(new[] { "Column 1", "Column 2", "Column 3" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(1, table.Rows[0][0].Row);
        Assert.Equal(PapersFingerprint.ComputeHeaderless(PaperFormat.Csv, 3),
            PapersFingerprint.Compute(PaperFormat.Csv, table));
    }

    [Fact]
    public async Task An_unterminated_quote_names_its_row_only()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader,
            Encoding.UTF8.GetBytes("a,\"b\n"), ".csv");
        Assert.Equal("Row 1: the value could not be read.", exception.Message);
    }

    [Fact]
    public async Task Renamed_binary_is_refused_by_first_bytes()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakePdf.NoTextLayer(), ".csv");
        Assert.Equal("The file does not start like CSV text, so it was refused.", exception.Message);
    }
}
