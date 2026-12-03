using System.Text;
using Application.Papers.Ports;
using Domain.Enums;
using Infrastructure.Papers.Readers;

namespace TrueBalance.Tests.Papers.Readers;

public class TxtPaperReaderTests
{
    private readonly TxtPaperReader _reader = new();

    [Fact]
    public void Supports_txt_only()
    {
        Assert.True(_reader.SupportsExtension(".txt"));
        Assert.False(_reader.SupportsExtension(".csv"));
    }

    [Fact]
    public async Task Plain_text_yields_lines_and_no_table()
    {
        var document = await ReaderTestHost.ReadAsync(_reader,
            Encoding.UTF8.GetBytes("just a note\nanother note\n"), ".txt");

        Assert.Equal(PaperFormat.Text, document.Format);
        Assert.Equal(2, document.Lines.Count);
        Assert.Equal("just a note", document.Lines[0].Text);
        Assert.Equal(1, document.Lines[0].Line);
        Assert.Equal(2, document.Lines[1].Line);
        Assert.Empty(document.Tables);
    }

    /// <summary>Fixed-width lines: every field starts at the same column, after at least two spaces.</summary>
    private static string FixedWidth(params (string Name, string Date, string Amount)[] rows)
        => string.Join('\n', rows.Select(r => $"{r.Name,-9}{r.Date,-12}{r.Amount}")) + "\n";

    [Fact]
    public async Task Five_lines_sharing_gaps_yield_one_guessed_table()
    {
        var text = FixedWidth(
            ("Name", "Date", "Amount"),
            ("Alpha", "2026-01-01", "10.00"),
            ("Beta", "2026-01-02", "20.50"),
            ("Gamma", "2026-01-03", "5.25"),
            ("Delta", "2026-01-04", "7.00"),
            ("Epsilon", "2026-01-05", "9.99"));

        var document = await ReaderTestHost.ReadAsync(_reader, Encoding.UTF8.GetBytes(text), ".txt");

        Assert.Equal(6, document.Lines.Count);
        var table = Assert.Single(document.Tables);
        Assert.Equal(new[] { "Name", "Date", "Amount" }, table.Headers);
        Assert.Equal(5, table.Rows.Count);
        Assert.Equal("Alpha", table.Rows[0][0].Text);
        Assert.Equal("2026-01-01", table.Rows[0][1].Text);
        Assert.Equal("10.00", table.Rows[0][2].Text);
        Assert.Equal(2, table.Rows[0][0].Row); // the header is line 1
        Assert.Equal(6, table.Rows[4][0].Row);
    }

    [Fact]
    public async Task Four_lines_sharing_gaps_stay_plain_lines()
    {
        var text = FixedWidth(
            ("Name", "Date", "Amount"),
            ("Alpha", "2026-01-01", "10.00"),
            ("Beta", "2026-01-02", "20.50"),
            ("Gamma", "2026-01-03", "5.25"));

        var document = await ReaderTestHost.ReadAsync(_reader, Encoding.UTF8.GetBytes(text), ".txt");

        Assert.Equal(4, document.Lines.Count);
        Assert.Empty(document.Tables);
    }

    [Fact]
    public async Task Renamed_binary_is_refused_by_first_bytes()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakePdf.NoTextLayer(), ".txt");
        Assert.Equal("The file does not start like text, so it was refused.", exception.Message);
    }
}
