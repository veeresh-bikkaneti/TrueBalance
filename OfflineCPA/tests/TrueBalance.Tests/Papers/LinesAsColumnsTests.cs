using System.Diagnostics;
using Application.Papers;
using Application.Papers.Model;
using Domain.Enums;

namespace TrueBalance.Tests.Papers;

/// <summary>BG-280: when a receipt is shown by its lines, when its own table stays, and how long that may take.</summary>
public sealed class LinesAsColumnsTests
{
    [Theory]
    [InlineData("5-Jan-2026")]
    [InlineData("05-Jan-26")]
    [InlineData("5 Jan 2026")]
    [InlineData("01/05/2026")]
    public void A_receipt_table_with_a_day_and_an_amount_on_each_row_stays_a_table(string day)
    {
        IReadOnlyList<PaperCell> Row(int row, string shop, string amount)
            => new[] { new PaperCell(day, 1, row, 0), new PaperCell(shop, 1, row, 1), new PaperCell(amount, 1, row, 2) };
        var table = new PaperTable(new[] { "Date", "Paid to", "Amount" }, new[] { Row(2, "Sample A", "4.50"), Row(3, "Sample B", "5.50") }, 1);
        var paper = Text("Pretend Shop") with { Tables = new[] { table } };

        Assert.Same(paper, LinesAsColumns.View(paper, "receipt"));
    }

    [Theory]
    [InlineData("Total 7.25", "Total", "7.25")]
    [InlineData("Total  $ 7.25", "Total", "7.25")]
    [InlineData("Refund (7.25)", "Refund", "(7.25)")]
    [InlineData("Visa 1234 7.25", "Visa 1234", "7.25")]
    [InlineData("Sold Jan 5, 2026", "Sold", "Jan 5, 2026")]
    [InlineData("Sold 5-Jan-2026", "Sold", "5-Jan-2026")]
    [InlineData("Paid: 01/05/2026", "Paid", "01/05/2026")]
    [InlineData("12 34 7.25", "Line 1", "12 34 7.25")]
    public void A_line_splits_into_its_label_and_its_value(string line, string label, string value)
    {
        var table = Assert.Single(LinesAsColumns.View(Text(line), "receipt").Tables);
        Assert.Equal(label, Assert.Single(table.Headers));
        Assert.Equal(value, Assert.Single(Assert.Single(table.Rows)).Text);
    }

    [Fact]
    public void Lines_with_the_same_label_each_get_their_own_name()
        => Assert.Equal(new[] { "Pens", "Pens (2)", "Pens (3)" },
            LinesAsColumns.View(Text("Pens 4.00", "Pens 4.00", "Pens 5.00"), "receipt").Tables[0].Headers);

    [Theory]
    [InlineData("words")]
    [InlineData("spaces")]
    [InlineData("same lines")]
    public void A_long_paper_is_shown_quickly(string shape)
    {
        var paper = shape switch
        {
            "words" => Text(string.Concat(Enumerable.Repeat("a ", 2000)) + "x"),
            "spaces" => Text("a" + new string(' ', 4000) + "x"),
            _ => Text(Enumerable.Repeat("Pens 4.00", 3000).ToArray())
        };
        var watch = Stopwatch.StartNew();
        LinesAsColumns.View(paper, "receipt");
        Assert.True(watch.ElapsedMilliseconds < 1000, $"{shape} took {watch.ElapsedMilliseconds} ms");
    }

    private static PaperDocument Text(params string[] lines) => new(PaperFormat.Text,
        lines.Select((line, i) => new PaperLine(line, 1, i + 1)).ToList(), Array.Empty<PaperTable>(), Array.Empty<string>());
}
