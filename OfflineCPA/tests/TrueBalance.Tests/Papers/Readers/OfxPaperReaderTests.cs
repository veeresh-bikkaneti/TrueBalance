using System.Text;
using Application.Papers.Ports;
using Domain.Enums;
using Infrastructure.Papers.Readers;

namespace TrueBalance.Tests.Papers.Readers;

public class OfxPaperReaderTests
{
    private readonly OfxPaperReader _reader = new();

    private const string Statement = """
        OFXHEADER:100
        DATA:OFXSGML
        <OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKTRANLIST>
        <STMTTRN><TRNTYPE>DEBIT<DTPOSTED>20260102<TRNAMT>-4.50<NAME>COFFEE SHOP
        <STMTTRN><TRNTYPE>CREDIT<DTPOSTED>20260103<TRNAMT>1200.00<MEMO>SALARY
        </BANKTRANLIST></STMTRS></OFX>
        """;

    [Fact]
    public void Supports_ofx_and_qfx()
    {
        Assert.True(_reader.SupportsExtension(".ofx"));
        Assert.True(_reader.SupportsExtension(".qfx"));
        Assert.False(_reader.SupportsExtension(".csv"));
    }

    [Fact]
    public async Task One_table_with_fixed_headers()
    {
        var document = await ReaderTestHost.ReadAsync(_reader, Encoding.UTF8.GetBytes(Statement), ".ofx");

        Assert.Equal(PaperFormat.Ofx, document.Format);
        var table = Assert.Single(document.Tables);
        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("2026-01-02", table.Rows[0][0].Text);
        Assert.Equal("COFFEE SHOP", table.Rows[0][1].Text);
        Assert.Equal("-4.50", table.Rows[0][2].Text);
        Assert.Equal(1, table.Rows[0][0].Row);
        Assert.Equal("2026-01-03", table.Rows[1][0].Text);
        Assert.Equal("SALARY", table.Rows[1][1].Text);
        Assert.Equal("1200.00", table.Rows[1][2].Text);
    }

    [Fact]
    public async Task Two_accounts_in_one_file_are_refused()
    {
        const string two = "<OFX><STMTRS></STMTRS><CCSTMTRS></CCSTMTRS></OFX>";
        var exception = await ReaderTestHost.RefusedAsync(_reader, Encoding.UTF8.GetBytes(two), ".qfx");
        Assert.Equal("The file holds more than one account; export one account at a time.", exception.Message);
    }

    [Fact]
    public async Task A_bad_amount_names_its_row_only()
    {
        const string bad = "<OFX><STMTRS><BANKTRANLIST><STMTTRN><DTPOSTED>20260102<TRNAMT>abc</STMTTRN></BANKTRANLIST></STMTRS></OFX>";
        var exception = await ReaderTestHost.RefusedAsync(_reader, Encoding.UTF8.GetBytes(bad), ".ofx");
        Assert.Equal("Row 1: the value could not be read.", exception.Message);
    }

    [Fact]
    public async Task Renamed_binary_is_refused_by_first_bytes()
    {
        var exception = await ReaderTestHost.RefusedAsync(_reader, FakePdf.NoTextLayer(), ".ofx");
        Assert.Equal("The file does not start like OFX text, so it was refused.", exception.Message);
    }
}
