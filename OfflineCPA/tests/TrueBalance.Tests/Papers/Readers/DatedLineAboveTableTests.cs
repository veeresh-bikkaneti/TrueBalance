using System.Text;

using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Infrastructure.Papers.Readers;
using Infrastructure.Pii;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;
using TrueBalance.Tests.Fakes;

namespace TrueBalance.Tests.Papers.Readers;

/// <summary>A money line written as a paragraph above a DOCX or HTML table stays a row, as it does in CSV.</summary>
public class DatedLineAboveTableTests
{
    private static readonly string[][] Body =
    {
        new[] { "Date", "Description", "Amount" },
        new[] { "03/02/2026", "Fake Shop", "-10.00" },
        new[] { "03/03/2026", "Fake Pay", "25.00" },
    };

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    public async Task A_dated_money_line_above_the_table_is_a_row_in_the_matching_columns(string extension)
    {
        var (document, table) = await Read(extension, Body, "Pretend Bank", "03/01/2026 Carried in deposit $1,250.00");

        Assert.Equal(3, table.Rows.Count);
        Assert.Equal(new[] { "03/01/2026", "Carried in deposit", "$1,250.00" }, table.Rows[0].Select(c => c.Text));
        Assert.Equal("Pretend Bank", Assert.Single(table.SkippedAbove)[0].Text);
        Assert.Contains("1 line above the header was skipped.", document.Warnings);
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    public async Task The_cells_follow_the_order_of_the_tables_columns(string extension)
    {
        var swapped = Body.Select(r => new[] { r[1], r[2], r[0] }).ToArray();
        var (_, table) = await Read(extension, swapped, "03/01/2026 Carried in deposit 250.00");

        Assert.Equal(new[] { "Carried in deposit", "250.00", "03/01/2026" }, table.Rows[0].Select(c => c.Text));
    }

    [Theory]
    [InlineData("Statement period 03/01/2026 to 03/31/2026")]
    [InlineData("03/01/2026 to 03/31/2026")]
    [InlineData("03/01/2026 through 3/31/26 interest earned 5.00")]
    [InlineData("Opening balance 250.00")]
    [InlineData("03/01/2026 Opening balance 250.00")]
    [InlineData("03/01/2026 Balance forward 250.00")]
    [InlineData("03/15/2026 Minimum payment due 35.00")]
    [InlineData("03/01/2026 Total deposits 250.00")]
    [InlineData("03/01/2026 Amount enclosed: 50.00")]
    [InlineData("03/01/2026 Fee was 5.00 now 9.00")]
    [InlineData("03/01/2026 Check number 1042")]
    [InlineData("03/01/2026 Refund - 25.00")]
    [InlineData("03/01/2026 Deposit 250.00 CR")]
    [InlineData("03/01/2026 250.00")]
    [InlineData("03/01/2026 Deposit 250.00 thank you")]
    [InlineData("03/01/2026 we will be closed on the holiday and your next fee will be 5.00")]
    [InlineData("03/02/2026 Largest purchase this month -10.00")]
    public async Task Anything_less_clear_stays_listed_as_skipped(string line)
    {
        foreach (var extension in new[] { ".docx", ".html" })
        {
            var (_, table) = await Read(extension, Body, line);

            Assert.Equal(2, table.Rows.Count);
            Assert.Equal(line, Assert.Single(table.SkippedAbove.Concat(table.BalanceLines))[0].Text);
        }
    }

    [Theory]
    [InlineData("Date,Description,Debit,Credit")]
    [InlineData("Date,Description,Amount,Balance")]
    [InlineData("Date,Description,Debit Amount")]
    [InlineData("Alpha,Beta,Gamma")]
    public async Task A_table_without_exactly_date_description_amount_gets_no_row(string header)
    {
        var columns = header.Split(',');
        string[][] rows = { columns, columns.Select((_, i) => i == 0 ? "03/02/2026" : "1.00").ToArray() };
        foreach (var extension in new[] { ".docx", ".html" })
        {
            var (_, table) = await Read(extension, rows, "03/01/2026 Carried in deposit 250.00");

            Assert.Single(table.Rows);
            Assert.Single(table.SkippedAbove);
        }
    }

    [Fact]
    public async Task A_line_the_page_holds_twice_stays_skipped()
    {
        var html = "<ul><li><p>03/01/2026 Carried in deposit 250.00</p></li></ul>" + Html(Body);
        var document = await ReaderTestHost.ReadAsync(new HtmlPaperReader(), Encoding.UTF8.GetBytes(html), ".html");

        Assert.Equal(2, Assert.Single(document.Tables).Rows.Count);
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    public async Task An_account_number_in_the_description_is_masked(string extension)
    {
        var (document, _) = await Read(extension, Body, "03/01/2026 Transfer from account 123456789012 250.00");

        var masked = IngestPapers.MaskModel(document, new MaskingPiiMasker());

        Assert.Equal(3, masked.Tables[0].Rows.Count);
        Assert.DoesNotContain(masked.Tables[0].Rows.SelectMany(r => r), c => c.Text.Contains("123456789012"));
        Assert.DoesNotContain(masked.Lines, l => l.Text.Contains("123456789012"));
    }

    private static string Html(string[][] rows)
        => "<table>" + string.Concat(rows.Select(r =>
            "<tr>" + string.Concat(r.Select(c => $"<td>{c}</td>")) + "</tr>")) + "</table>";

    private static async Task<(PaperDocument, PaperTable)> Read(string extension, string[][] rows, params string[] above)
    {
        var bytes = extension == ".docx"
            ? FakeDocx.WithBody(string.Concat(above.Select(FakeDocx.Paragraph)) + FakeDocx.Table(rows))
            : Encoding.UTF8.GetBytes(string.Concat(above.Select(a => $"<p>{a}</p>")) + Html(rows));
        IPaperReader reader = extension == ".docx" ? new DocxPaperReader() : new HtmlPaperReader();
        var document = await ReaderTestHost.ReadAsync(reader, bytes, extension);
        return (document, Assert.Single(document.Tables));
    }
}
