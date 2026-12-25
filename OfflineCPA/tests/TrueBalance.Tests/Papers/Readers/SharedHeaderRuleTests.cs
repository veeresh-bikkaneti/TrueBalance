using System.Text;
using Infrastructure.Papers.Readers;
using Application.Papers.Ports;

namespace TrueBalance.Tests.Papers.Readers;

public class SharedHeaderRuleTests
{
    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".txt")]
    public async Task A_title_row_above_the_header_is_not_the_header(string extension)
    {
        string[][] rows =
        {
            new[] { "Pretend Bank", "of Nowhere", "" },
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

        var table = Assert.Single((await ReaderTestHost.ReadAsync(reader, bytes, extension)).Tables);

        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(4, table.Rows.Count);
    }
}
