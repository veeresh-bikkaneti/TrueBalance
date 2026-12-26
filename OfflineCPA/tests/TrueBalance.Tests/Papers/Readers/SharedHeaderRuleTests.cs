using System.Text;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;
using TrueBalance.Tests.Fakes;
using Infrastructure.Pii;
using Infrastructure.Pii.Detectors;
using Domain.Pii;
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
    public async Task A_money_line_or_notice_above_the_header_is_listed_and_never_a_row(string extension)
    {
        // BG-286: a line above the detected header is never posted on its own, in any format.
        var (document, table) = await Read(extension, new[]
        {
            new[] { "", "Available credit", "5000.00" },
            new[] { "2025-12-31", "Carried in deposit", "250.00" },
        });

        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(4, table.Rows.Count);
        var listed = NotRead(document).Select(n => n.Text).ToList();
        Assert.Equal(2, listed.Count);
        Assert.Contains("Available credit", listed[0]);
        Assert.Contains("Carried in deposit", listed[1]);
        Assert.Contains("2 lines above the header were skipped.", document.Warnings);
        Assert.Equal(2, IngestPapers.MaskModel(document, new MaskingPiiMasker()).Tables[0].SkippedAbove.Count);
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

    /// <summary>BG-283: any row can be picked in any format, and picking the first one again loses nothing.</summary>
    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".txt")]
    [InlineData(".pdf")]
    [InlineData(".csv")]
    public async Task A_person_can_pick_another_header_row_and_go_back(string extension)
    {
        var (_, table) = await Read(extension, Array.Empty<string[]>());
        Assert.Equal(0, Application.Papers.Headers.HeaderPick.Choices(table).Current);

        var moved = Application.Papers.Headers.HeaderPick.Pick(table, 1)!;
        Assert.Equal(table.Rows[0].Select(c => c.Text), moved.Headers);
        Assert.Equal(3, moved.Rows.Count);
        Assert.Single(moved.SkippedAbove);

        var back = Application.Papers.Headers.HeaderPick.Pick(moved, 0)!;
        Assert.Equal(new[] { "Date", "Description", "Amount" }, back.Headers);
        Assert.Equal(table.Rows.Select(r => string.Join("|", r.Select(c => c.Text))), back.Rows.Select(r => string.Join("|", r.Select(c => c.Text))));
        Assert.Empty(back.SkippedAbove);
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

    [Theory]
    [InlineData(".csv")]
    [InlineData(".pdf")]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".txt")]
    public async Task A_balance_line_above_or_inside_the_table_is_listed_and_never_read(string extension)
    {
        var (document, table) = await Read(extension,
            new[] { new[] { "2025-12-31", "Opening balance", "500.00" }, new[] { "2025-12-31", "Fake Early", "-3.00" } },
            new[] { new[] { "2026-01-05", "Closing balance", "509.00" } });

        Assert.Equal(new[] { "Date", "Description", "Amount" }, table.Headers);
        Assert.Equal(4, table.Rows.Count);
        Assert.Contains(NotRead(document), n => n.Text.Contains("Fake Early"));
        Assert.DoesNotContain(table.Rows, row => row.Any(c => c.Text.Contains("balance")));
        var balances = NotRead(document).Where(n => n.Reason == "Balance line").Select(n => n.Text).ToList();
        Assert.Equal(2, balances.Count);
        Assert.Contains("Opening balance", balances[0]);
        Assert.Contains("Closing balance", balances[1]);

        var masked = IngestPapers.MaskModel(document, new MaskingPiiMasker()).Tables[0];
        Assert.Equal(2, NotRead(document with { Tables = new[] { masked } }).Count(n => n.Reason == "Balance line"));
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    public async Task A_balance_paragraph_above_the_table_is_listed(string extension)
    {
        string[][] rows =
        {
            new[] { "Date", "Description", "Amount" },
            new[] { "2026-01-02", "Fake Shop", "-10.00" },
        };
        const string balance = "Previous balance: 500.00";
        var bytes = extension == ".docx"
            ? FakeDocx.WithBody(FakeDocx.Paragraph(balance) + FakeDocx.Table(rows))
            : Encoding.UTF8.GetBytes($"<p>{balance}</p><table>" + string.Concat(rows.Select(r =>
                "<tr>" + string.Concat(r.Select(c => $"<td>{c}</td>")) + "</tr>")) + "</table>");
        IPaperReader reader = extension == ".docx" ? new DocxPaperReader() : new HtmlPaperReader();
        var document = await ReaderTestHost.ReadAsync(reader, bytes, extension);

        var line = Assert.Single(NotRead(document));
        Assert.Equal("Balance line", line.Reason);
        Assert.Contains("Previous balance", line.Text);
    }

    [Theory]
    [InlineData(".csv")]
    [InlineData(".pdf")]
    [InlineData(".docx")]
    [InlineData(".html")]
    [InlineData(".txt")]
    public async Task A_payment_that_mentions_a_balance_is_still_a_payment(string extension)
    {
        var (document, table) = await Read(extension, new[] { new[] { "", "", "" } },
            new[] { new[] { "2026-01-06", "Payment on previous balance", "-120.00" } });

        Assert.Contains(table.Rows, row => row[1].Text == "Payment on previous balance");
        Assert.DoesNotContain(NotRead(document), n => n.Reason == "Balance line");
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task Every_page_of_a_statement_is_read(bool headerRepeats, int rowsOnPageTwo)
    {
        string[] header = { "Date", "Description", "Amount" };
        var first = new List<string[]> { header };
        for (var i = 1; i <= 3; i++) first.Add(new[] { $"2026-03-0{i}", "Fake Shop", "-3.00" });
        first.Add(new[] { "Ending balance 937.15" });
        var second = new List<string[]>();
        if (headerRepeats) second.Add(header);
        for (var i = 1; i <= rowsOnPageTwo; i++) second.Add(new[] { $"2026-03-1{i}", "Fake Cafe", "-4.00" });
        second.Add(new[] { "Ending balance 1,038.66" });
        static (double, double, string)[] Words(List<string[]> rows) => rows.SelectMany((r, line) => r
            .Select((text, column) => (50.0 + column * 150, 700.0 - line * 20, text))).ToArray();

        var document = await ReaderTestHost.ReadAsync(
            new PdfPaperReader(), FakePdf.WithPages(Words(first), Words(second)), ".pdf");

        var table = Assert.Single(document.Tables);
        Assert.Equal(3 + rowsOnPageTwo, table.Rows.Count);
        Assert.Equal(2, NotRead(document).Count(n => n.Reason == "Balance line"));
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".html")]
    public async Task Every_paragraph_above_the_table_is_listed(string extension)
    {
        string[][] rows =
        {
            new[] { "Date", "Description", "Amount" },
            new[] { "2026-01-02", "Fake Shop", "-10.00" },
        };
        string[] above = { "Pretend Bank", "03/01/2026 Carried in deposit 250.00" };
        const string below = "Thank you for banking";
        var bytes = extension == ".docx"
            ? FakeDocx.WithBody(string.Concat(above.Select(FakeDocx.Paragraph)) + FakeDocx.Table(rows) + FakeDocx.Paragraph(below))
            : Encoding.UTF8.GetBytes(string.Concat(above.Select(a => $"<p>{a}</p>")) + "<table>" + string.Concat(rows.Select(r =>
                "<tr>" + string.Concat(r.Select(c => $"<td>{c}</td>")) + "</tr>")) + $"</table><p>{below}</p>");
        IPaperReader reader = extension == ".docx" ? new DocxPaperReader() : new HtmlPaperReader();
        var document = await ReaderTestHost.ReadAsync(reader, bytes, extension);

        Assert.Equal(above, NotRead(document).Select(n => n.Text));
        Assert.Contains("2 lines above the header were skipped.", document.Warnings);
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("expense")]
    public async Task A_balance_line_is_listed_for_receipts_and_expenses_too(string kind)
    {
        var (document, _) = await Read(".csv", new[] { "2025-12-31", "Closing balance", "210.00" });
        IPaperKind paper = kind == "receipt"
            ? new Infrastructure.Papers.Kinds.Receipt.ReceiptKind()
            : new Infrastructure.Papers.Kinds.Expense.ExpenseReportKind();

        var line = Assert.Single(paper.NotRead(document, new PaperTemplate()));

        Assert.Equal("Balance line", line.Reason);
        Assert.Contains("Closing balance", line.Text);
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

    private static async Task<(PaperDocument, PaperTable)> Read(string extension, string[][] above, string[][]? below = null)
    {
        string[][] body =
        {
            new[] { "Date", "Description", "Amount" },
            new[] { "2026-01-02", "Fake Shop", "-10.00" },
            new[] { "2026-01-03", "Fake Pay", "25.00" },
            new[] { "2026-01-04", "Fake Fee", "-1.00" },
            new[] { "2026-01-05", "Fake Gas", "-2.00" },
        };
        var rows = above.Concat(body).Concat(below ?? Array.Empty<string[]>()).ToArray();
        var bytes = extension switch
        {
            ".docx" => FakeDocx.WithBody(FakeDocx.Table(rows)),
            ".html" => Encoding.UTF8.GetBytes("<table>" + string.Concat(rows.Select(r =>
                "<tr>" + string.Concat(r.Select(c => $"<td>{c}</td>")) + "</tr>")) + "</table>"),
            ".pdf" => FakePdf.WithWords(rows.SelectMany((r, line) => r
                .Select((text, column) => (X: 50.0 + column * 150, Y: 700.0 - line * 20, Text: text))
                .Where(word => word.Text.Length > 0)).ToArray()),
            ".csv" => Encoding.UTF8.GetBytes(string.Join('\n', rows.Select(r => string.Join(',', r)))),
            _ => Encoding.UTF8.GetBytes(string.Join('\n', rows.Select(r => $"{r[0],-16}{r[1],-32}{r[2]}"))),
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
