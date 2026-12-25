using System.Text;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Infrastructure.Papers.Kinds;
using Infrastructure.Papers.Readers;

namespace TrueBalance.Tests.Papers.Readers;

public class SharedHeaderRuleTests
{
    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".txt")]
    [InlineData(".pdf")]
    [InlineData(".csv")]
    public async Task A_title_row_above_the_header_is_skipped_and_listed(string extension)
    {
        var (document, table) = await Read(extension, new[] { "Pretend Bank", "of Nowhere", "" });
        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(4, table.Rows.Count);
        Assert.Contains("Pretend Bank", Assert.Single(NotRead(document)).Text);
        Assert.Contains("1 line above the header was skipped.", document.Warnings);
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".txt")]
    [InlineData(".pdf")]
    [InlineData(".csv")]
    public async Task A_row_with_a_date_and_an_amount_above_the_header_is_never_dropped(string extension)
    {
        var (_, table) = await Read(extension, new[] { "2025-12-31", "Fake Early", "-3.00" });

        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Contains(table.Rows, row => row[1].Text == "Fake Early");
        Assert.Equal(5, table.Rows.Count);
    }

    [Theory]
    [InlineData(".docx", true)]
    [InlineData(".html", true)]
    [InlineData(".txt", true)]
    [InlineData(".pdf", true)]
    [InlineData(".csv", true)]
    [InlineData(".docx", false)]
    [InlineData(".html", false)]
    [InlineData(".txt", false)]
    [InlineData(".pdf", false)]
    [InlineData(".csv", false)]
    public async Task A_title_row_among_kept_upper_rows_is_listed(string extension, bool titleFirst)
    {
        string[] title = { "Pretend Bank", "of Nowhere", "" };
        string[] money = { "2025-12-31", "Fake Early", "-3.00" };
        var (document, table) = await Read(extension, titleFirst ? new[] { title, money } : new[] { money, title });

        Assert.Contains(table.Rows, row => row[1].Text == "Fake Early");
        Assert.Equal(5, table.Rows.Count);
        Assert.Contains("Pretend Bank", Assert.Single(NotRead(document)).Text);
        Assert.Contains("1 line above the header was skipped.", document.Warnings);
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".csv")]
    public async Task A_skipped_row_is_listed_as_one_whole_cell(string extension)
    {
        var (_, table) = await Read(extension, new[] { "Pretend Bank", "of Nowhere", "" });
        Assert.Equal("Pretend Bank of Nowhere", Assert.Single(Assert.Single(table.SkippedAbove)).Text);
    }

    [Fact]
    public async Task A_csv_that_is_only_a_header_keeps_it_as_the_header()
    {
        var reader = new CsvPaperReader();
        var document = await ReaderTestHost.ReadAsync(reader, Encoding.UTF8.GetBytes("Date,Description,Amount\n"), ".csv");
        var table = Assert.Single(document.Tables);
        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Empty(table.Rows);
    }

    private static IReadOnlyList<NotReadLine> NotRead(PaperDocument document)
    {
        var map = new Dictionary<string, FieldMapEntry?>
        {
            ["date"] = new(0), ["description"] = new(1), ["amount"] = new(2),
        };
        return new StatementKind().NotRead(document, new PaperTemplate
        {
            KindId = "statement", FieldMapJson = FieldMapEntry.ToJson(map),
            OptionsJson = PaperOptions.Default.ToJson(), LayoutConfirmed = true,
        });
    }

    private static Task<(PaperDocument, PaperTable)> Read(string extension, string[] firstRow)
        => Read(extension, new[] { firstRow });

    private static async Task<(PaperDocument, PaperTable)> Read(string extension, string[][] above)
    {
        string[][] body =
        {
            new[] { "Date", "Description", "Amount" },
            new[] { "2026-01-02", "Fake Shop", "-10.00" },
            new[] { "2026-01-03", "Fake Pay", "25.00" },
            new[] { "2026-01-04", "Fake Fee", "-1.00" },
            new[] { "2026-01-05", "Fake Gas", "-2.00" },
        };
        var rows = above.Concat(body).ToArray();
        var bytes = extension switch
        {
            ".docx" => FakeDocx.WithBody(FakeDocx.Table(rows)),
            ".html" => Encoding.UTF8.GetBytes("<table>" + string.Concat(rows.Select(r =>
                "<tr>" + string.Concat(r.Select(c => $"<td>{c}</td>")) + "</tr>")) + "</table>"),
            ".pdf" => FakePdf.WithWords(rows.SelectMany((r, line) => r
                .Select((text, column) => (X: 50.0 + column * 150, Y: 700.0 - line * 20, Text: text))
                .Where(word => word.Text.Length > 0)).ToArray()),
            ".csv" => Encoding.UTF8.GetBytes(string.Join('\n', rows.Select(r => string.Join(',', r)))),
            _ => Encoding.UTF8.GetBytes(string.Join('\n', rows.Select(r => $"{r[0],-16}{r[1],-16}{r[2]}"))),
        };
        IPaperReader reader = extension switch
        {
            ".docx" => new DocxPaperReader(),
            ".html" => new HtmlPaperReader(),
            ".pdf" => new PdfPaperReader(),
            ".csv" => new CsvPaperReader(),
            _ => new TxtPaperReader(),
        };
        var document = await ReaderTestHost.ReadAsync(reader, bytes, extension);
        return (document, Assert.Single(document.Tables));
    }
}
