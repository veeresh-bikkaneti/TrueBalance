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
    public async Task A_title_row_above_the_header_is_skipped_and_listed(string extension)
    {
        var (document, table) = await Read(extension, new[] { "Pretend Bank", "of Nowhere", "" });
        var map = new Dictionary<string, FieldMapEntry?>
        {
            ["date"] = new(0), ["description"] = new(1), ["amount"] = new(2),
        };
        var template = new PaperTemplate
        {
            KindId = "statement", FieldMapJson = FieldMapEntry.ToJson(map),
            OptionsJson = PaperOptions.Default.ToJson(), LayoutConfirmed = true,
        };

        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(4, table.Rows.Count);
        Assert.Contains("Pretend Bank", Assert.Single(new StatementKind().NotRead(document, template)).Text);
        Assert.Contains("1 line above the header was skipped.", document.Warnings);
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".txt")]
    public async Task A_row_with_a_date_and_an_amount_above_the_header_is_never_dropped(string extension)
    {
        var (_, table) = await Read(extension, new[] { "2025-12-31", "Fake Early", "-3.00" });

        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Contains(table.Rows, row => row[1].Text == "Fake Early");
        Assert.Equal(5, table.Rows.Count);
    }

    private static async Task<(PaperDocument, PaperTable)> Read(string extension, string[] firstRow)
    {
        string[][] rows =
        {
            firstRow,
            new[] { "Date", "Description", "Amount" },
            new[] { "2026-01-02", "Fake Shop", "-10.00" },
            new[] { "2026-01-03", "Fake Pay", "25.00" },
            new[] { "2026-01-04", "Fake Fee", "-1.00" },
            new[] { "2026-01-05", "Fake Gas", "-2.00" },
        };
        var bytes = extension switch
        {
            ".docx" => FakeDocx.WithBody(FakeDocx.Table(rows)),
            ".html" => Encoding.UTF8.GetBytes("<table>" + string.Concat(rows.Select(r =>
                "<tr>" + string.Concat(r.Select(c => $"<td>{c}</td>")) + "</tr>")) + "</table>"),
            _ => Encoding.UTF8.GetBytes(string.Join('\n', rows.Select(r => $"{r[0],-16}{r[1],-16}{r[2]}"))),
        };
        IPaperReader reader = extension switch
        {
            ".docx" => new DocxPaperReader(),
            ".html" => new HtmlPaperReader(),
            _ => new TxtPaperReader(),
        };
        var document = await ReaderTestHost.ReadAsync(reader, bytes, extension);
        return (document, Assert.Single(document.Tables));
    }
}
