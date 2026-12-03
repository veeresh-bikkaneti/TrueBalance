using System.Text;
using Application.Papers.Ports;
using Domain.Enums;
using Infrastructure.Papers.Readers;

namespace TrueBalance.Tests.Papers.Readers;

public class DocxPaperReaderTests
{
    private readonly DocxPaperReader _reader = new();

    private static byte[] SampleDocx()
        => FakeDocx.WithBody(
            FakeDocx.Paragraph("Statement January") +
            FakeDocx.Table(
                new[] { "Date", "Description", "Amount" },
                new[] { "2026-01-02", "COFFEE", "-4.50" },
                new[] { "2026-01-03", "PAY", "1200.00" }));

    [Fact]
    public void Supports_docx_only()
    {
        Assert.True(_reader.SupportsExtension(".docx"));
        Assert.False(_reader.SupportsExtension(".docm"));
        Assert.False(_reader.SupportsExtension(".doc"));
    }

    [Fact]
    public async Task Reads_paragraphs_and_tables_from_the_main_part()
    {
        var document = await ReaderTestHost.ReadAsync(_reader, SampleDocx(), ".docx");

        Assert.Equal(PaperFormat.Word, document.Format);
        var line = Assert.Single(document.Lines);
        Assert.Equal("Statement January", line.Text);
        Assert.Equal(1, line.Line);

        var table = Assert.Single(document.Tables);
        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("2026-01-02", table.Rows[0][0].Text);
        Assert.Equal("COFFEE", table.Rows[0][1].Text);
        Assert.Equal("-4.50", table.Rows[0][2].Text);
        Assert.Equal(2, table.Rows[0][0].Row); // the header row is row 1
        Assert.Equal(1, table.Rows[0][1].Column);
        Assert.Equal("1200.00", table.Rows[1][2].Text);
    }

    [Fact]
    public async Task Renamed_non_zip_is_refused_by_first_bytes()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, Encoding.UTF8.GetBytes("plain text, not a zip"), ".docx");
        Assert.Equal("The file does not start like a .docx, so it was refused.", exception.Message);
    }

    [Fact]
    public async Task Zip_without_a_word_document_part_is_refused()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakeDocx.WithoutDocumentPart(), ".docx");
        Assert.Equal("The file is a zip without a Word document part, so it was refused.", exception.Message);
    }

    [Fact]
    public async Task Docm_is_refused()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, SampleDocx(), ".docm");
        Assert.Equal("Only .docx is read; .doc and .docm are refused.", exception.Message);
    }

    [Fact]
    public async Task Zip_over_200_entries_is_refused()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakeDocx.WithExtraEntries(201), ".docx");
        Assert.Equal("The file's zip holds more than 200 entries, so it was refused.", exception.Message);
    }

    [Fact]
    public async Task Zip_over_50_MB_uncompressed_is_refused()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakeDocx.WithHugeEntry(), ".docx");
        Assert.Equal("The file's zip holds more than 50 MB uncompressed, so it was refused.", exception.Message);
    }

    [Fact]
    public async Task Zip_whose_entry_understates_its_declared_size_is_refused_by_counting_real_bytes()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakeDocx.WithLyingEntrySize(), ".docx");
        Assert.Equal("The file's zip holds more than 50 MB uncompressed, so it was refused.", exception.Message);
    }
}
