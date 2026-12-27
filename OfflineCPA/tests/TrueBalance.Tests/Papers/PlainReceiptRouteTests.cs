using System.Text;
using System.Text.Json;
using TrueBalance.Tests.Contract;
using TrueBalance.Tests.Papers.Readers;

namespace TrueBalance.Tests.Papers;

/// <summary>BG-280 through the real host: a receipt that is only lines of text can be mapped and added.</summary>
public sealed class PlainReceiptRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-plain-receipt", Guid.NewGuid().ToString("N"));

    public PlainReceiptRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static readonly string[] Unlabelled = { "Pretend Corner Shop", "Receipt", "01/05/2026", "Paper clips 3.25", "Pens 4.00", "Total $7.25" };

    private static byte[] Pdf(params string[] lines)
        => FakePdf.WithWords(lines.Select((text, i) => (72d, 700d - i * 14, text)).ToArray());

    public static TheoryData<string> Formats => new() { "pdf", "txt" };

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task A_receipt_with_no_columns_is_mapped_by_its_lines_and_added(string format)
    {
        var (preview, added) = await RunAsync(Unlabelled, format);
        var headers = Headers(preview);
        Assert.Equal(new[] { "Line 1", "Line 2", "Line 3", "Paper clips", "Pens", "Total" }, headers);
        Assert.Equal(-1, preview.GetProperty("headerLine").GetInt32());
        AssertOneExpense(added);
    }

    [Fact]
    public async Task A_label_and_value_receipt_in_two_columns_is_one_receipt()
    {
        var pdf = FakePdf.WithWords((72, 700, "Merchant:"), (300, 700, "Pretend Corner Shop"),
            (72, 686, "Date:"), (300, 686, "01/05/2026"), (72, 672, "Total:"), (300, 672, "7.25"));
        AssertOneExpense((await RunAsync(pdf, "pdf")).Expenses);
    }

    [Theory]
    [InlineData("Pretend Corner Shop\nReceipt\n01/05/2026\n3.25\n4.00\n7.25", "Sample Bakery\nReceipt\n01/06/2026\n9.00\n10.00\n1.00", false)]
    [InlineData("Merchant: Pretend Corner Shop\nDate: 01/05/2026\nTotal: 7.25", "Merchant: Sample Bakery\nDate: 01/06/2026\nTotal: 9.00", true)]
    public async Task A_saved_layout_fits_another_receipt_only_when_every_line_has_its_own_label(string first, string second, bool fits)
    {
        await using var host = await TestHost.OpenAsync(_root);
        await RunAsync(host, Encoding.UTF8.GetBytes(first), "txt");
        var paper = await host.UploadAsync(Encoding.UTF8.GetBytes(second), "next.txt");

        var answer = await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "receipt" });

        Assert.Equal(fits, answer.GetProperty("templateId").ValueKind == JsonValueKind.String);
        Assert.Equal(fits ? "done" : "needsYou", answer.GetProperty("layoutStage").GetString(), ignoreCase: true);
    }

    private static string[] Headers(JsonElement preview) => preview.GetProperty("tables")[0].GetProperty("headers")
        .EnumerateArray().Select(h => h.GetString()!).ToArray();

    private static void AssertOneExpense(JsonElement expenses)
    {
        var expense = Assert.Single(expenses.EnumerateArray());
        Assert.Equal(7.25m, expense.GetProperty("amount").GetDecimal());
        Assert.Contains("2026-01-05", expense.GetRawText());
    }

    private Task<(JsonElement Preview, JsonElement Expenses)> RunAsync(string[] lines, string format)
        => RunAsync(format == "pdf" ? Pdf(lines) : Encoding.UTF8.GetBytes(string.Join('\n', lines)), format);

    private async Task<(JsonElement Preview, JsonElement Expenses)> RunAsync(byte[] bytes, string format)
    {
        await using var host = await TestHost.OpenAsync(_root);
        return await RunAsync(host, bytes, format);
    }

    private static async Task<(JsonElement Preview, JsonElement Expenses)> RunAsync(TestHost host, byte[] bytes, string format)
    {
        var paper = await host.UploadAsync(bytes, "till." + format);
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "receipt" });
        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=50");
        // What the person picks: the shop line, the day and the total, each by its own line.
        var row = preview.GetProperty("tables")[0].GetProperty("rows")[0].EnumerateArray().Select(c => c.GetProperty("text").GetString()!).ToList();
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake till roll",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = row.IndexOf("01/05/2026") },
                ["paidTo"] = new { column = 0 },
                ["amount"] = new { column = row.IndexOf("7.25") }
            },
            options = (object?)null
        });
        Assert.Equal(1, (await host.GetAsync($"/api/papers/{paper}/review")).GetProperty("records").GetArrayLength());
        await host.PostAsync($"/api/papers/{paper}/add", new { });
        return (preview, await host.GetAsync("/api/expenses"));
    }
}
