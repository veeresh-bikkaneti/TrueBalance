using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-272, through the real HTTP host from fresh books: a check that had nothing to look at says
/// "notChecked", never "passed". Fixtures are fake. [Tested]
/// </summary>
public sealed class NoFalseGreenRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-false-green", Guid.NewGuid().ToString("N"));

    public NoFalseGreenRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<Dictionary<string, string>> ChecksAsync(string kindId, string csv, params string[] fields)
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(csv, "paper.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Layout",
            fieldMap = fields.Select((name, column) => (name, column))
                .ToDictionary(f => f.name, f => (object?)new { column = f.column }),
            options = (object?)null,
        });
        var review = await host.GetAsync($"/api/papers/{paper}/review");
        return review.GetProperty("checks").EnumerateArray().ToDictionary(
            c => c.GetProperty("title").GetString()!, c => c.GetProperty("status").GetString()!);
    }

    [Fact]
    public async Task Expense_report_with_nothing_to_compare_is_not_checked()
    {
        // No total line, nothing says how it was paid, no receipt column, nothing in Expenses yet.
        var checks = await ChecksAsync("expense-report",
            "Date,Paid To,Amount,Purpose\n01/04/2026,Supply store,45.20,Paper\n",
            "date", "paidTo", "amount", "purpose");

        Assert.Equal("notChecked", checks["Total adds up"]);
        Assert.Equal("notChecked", checks["Receipts"]);
        Assert.Equal("notChecked", checks["Paid with a personal card"]);
        Assert.Equal("notChecked", checks["Already in Expenses"]);
        Assert.Equal("passed", checks["Every line read"]);
    }

    [Fact]
    public async Task Receipt_on_fresh_books_has_no_rows_to_compare_with()
    {
        var checks = await ChecksAsync("receipt",
            "Date,Paid To,Amount\n01/09/2026,Taxi,23.00\n", "date", "paidTo", "amount");

        Assert.Equal("notChecked", checks["Already in your books"]);
    }

    [Fact]
    public async Task A_skipped_row_means_not_every_line_was_read()
    {
        var checks = await ChecksAsync("statement",
            "Date,Description,Amount\n01/09/2026,Taxi,-23.00\nnot a date,Lunch,-12.00\n", "date", "description", "amount");

        Assert.Equal("warning", checks["Every line read"]);
    }

    [Fact]
    public async Task A_total_line_that_matches_still_passes_through_the_real_reader()
    {
        var checks = await ChecksAsync("expense-report",
            "Total 45.20\nDate,Paid To,Amount,Purpose\n01/04/2026,Supply store,45.20,Paper\n",
            "date", "paidTo", "amount", "purpose");

        Assert.Equal("passed", checks["Total adds up"]);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    public async Task A_row_with_no_readable_amount_is_listed_not_a_server_error(string amount)
    {
        var checks = await ChecksAsync("statement",
            $"Date,Description,Amount\n01/09/2026,Taxi,-23.00\n01/10/2026,Lunch,{amount}\n", "date", "description", "amount");

        Assert.Equal("warning", checks["Every line read"]);
    }

    [Fact]
    public async Task Preamble_and_total_lines_are_not_skipped_transactions()
    {
        var checks = await ChecksAsync("statement",
            "Sample statement\nDate,Description,Amount\n01/09/2026,Taxi,-23.00\n01/31/2026,Closing balance,\nTotal,,-23.00\n",
            "date", "description", "amount");

        Assert.Equal("passed", checks["Every line read"]);
    }

    [Fact]
    public async Task A_shop_whose_name_starts_with_Total_still_counts_as_a_skipped_row()
    {
        var checks = await ChecksAsync("statement",
            "Date,Description,Amount\n01/09/2026,Taxi,-23.00\n,Total Sample Store,-5.00\n", "date", "description", "amount");

        Assert.Equal("warning", checks["Every line read"]);
    }

    [Fact]
    public async Task A_paper_with_no_readable_amount_at_all_says_why_and_is_not_a_server_error()
    {
        var error = await Record.ExceptionAsync(() => ChecksAsync("statement",
            "Date,Description,Amount\n01/09/2026,Taxi,abc\n", "date", "description", "amount"));

        Assert.NotNull(error);
        Assert.DoesNotContain("answered 500", error.Message);
        Assert.Contains("readable amount", error.Message);
    }

    [Fact]
    public async Task First_statement_has_no_rows_to_compare_with()
    {
        var checks = await ChecksAsync("statement",
            "Date,Description,Amount\n01/09/2026,Taxi,-23.00\n", "date", "description", "amount");

        Assert.Equal("notChecked", checks["Already in your books"]);
    }
}
