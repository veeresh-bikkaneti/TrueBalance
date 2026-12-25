using System.Text;
using Application.Papers.Ports;
using Domain.Enums;
using Infrastructure.Papers.Readers;

namespace TrueBalance.Tests.Papers.Readers;

public class PdfPaperReaderTests
{
    private readonly PdfPaperReader _reader = new();

    [Fact]
    public async Task Title_and_address_lines_above_the_table_are_neither_headers_nor_columns()
    {
        var words = new List<(double, double, string)>
        {
            (40, 780, "Pretend"), (90, 780, "Bank"), (125, 780, "of"), (145, 780, "Nowhere"),
            (40, 766, "1"), (60, 766, "Imaginary"), (115, 766, "Lane"),
        };
        for (var i = 0; i < 10; i++) words.Add((40, 752 - (i * 12), "notice"));
        words.AddRange(new (double, double, string)[]
        {
            (40, 600, "Date"), (200, 600, "Description"), (350, 600, "Amount"), (450, 600, "Balance"),
            (40, 586, "2026-01-02"), (200, 586, "COFFEE"), (350, 586, "-4.50"), (450, 586, "95.50"),
            (40, 572, "2026-01-03"), (200, 572, "PAY"), (350, 572, "10.00"), (450, 572, "105.50"),
        });

        var document = await ReaderTestHost.ReadAsync(_reader, FakePdf.WithWords(words.ToArray()), ".pdf");

        var table = Assert.Single(document.Tables);
        Assert.Equal(new[] { "Date", "Description", "Amount", "Balance" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("COFFEE", table.Rows[0][1].Text);
    }

    [Fact]
    public void Supports_pdf_only()
    {
        Assert.True(_reader.SupportsExtension(".pdf"));
        Assert.True(_reader.SupportsExtension(".PDF"));
        Assert.False(_reader.SupportsExtension(".docx"));
    }

    [Fact]
    public async Task Reads_words_into_lines_and_a_position_guess_table()
    {
        var pdf = FakePdf.WithWords(
            (40, 750, "2026-01-02"), (200, 750, "COFFEE"), (400, 750, "-4.50"),
            (40, 736, "2026-01-03"), (200, 736, "PAY"), (400, 736, "1200.00"),
            (40, 722, "2026-01-04"), (200, 722, "GAS"), (400, 722, "-31.10"),
            (40, 708, "2026-01-05"), (200, 708, "BOOKS"), (400, 708, "-12.99"),
            (40, 694, "2026-01-06"), (200, 694, "TEA"), (400, 694, "-3.25"));

        var document = await ReaderTestHost.ReadAsync(_reader, pdf, ".pdf");

        Assert.Equal(PaperFormat.Pdf, document.Format);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(5, document.Lines.Count);
        Assert.Equal("2026-01-02 COFFEE -4.50", document.Lines[0].Text);
        Assert.Equal(1, document.Lines[0].Page);
        Assert.Equal(1, document.Lines[0].Line);
        Assert.Equal("2026-01-06 TEA -3.25", document.Lines[4].Text);

        var table = Assert.Single(document.Tables);
        Assert.Equal(1, table.Page);
        Assert.Equal(5, table.Rows.Count);
        Assert.Equal(3, table.Rows[0].Count);
        Assert.Equal("2026-01-02", table.Rows[0][0].Text);
        Assert.Equal("COFFEE", table.Rows[0][1].Text);
        Assert.Equal("-4.50", table.Rows[0][2].Text);
        Assert.Equal(1, table.Rows[0][0].Row);
        Assert.Equal(0, table.Rows[0][0].Column);
        Assert.Equal(2, table.Rows[1][2].Column);
    }

    [Fact]
    public async Task Renamed_non_pdf_is_refused_by_first_bytes()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, Encoding.UTF8.GetBytes("hello, not a pdf"), ".pdf");
        Assert.Equal("The file does not start like a PDF, so it was refused.", exception.Message);
    }

    [Fact]
    public async Task Scanned_pdf_stops_with_the_scan_message()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakePdf.NoTextLayer(), ".pdf");
        Assert.Equal("This PDF is a scan. Reading scans comes later.", exception.Message);
    }

    [Fact]
    public async Task Over_the_20_MB_cap_is_refused()
    {
        var big = new byte[20 * 1024 * 1024 + 1];
        Array.Copy(Encoding.ASCII.GetBytes("%PDF-"), big, 5);
        var exception = await ReaderTestHost.RefusedAsync(_reader, big, ".pdf");
        Assert.Equal("The file exceeds the 20 MB size limit.", exception.Message);
    }
}
