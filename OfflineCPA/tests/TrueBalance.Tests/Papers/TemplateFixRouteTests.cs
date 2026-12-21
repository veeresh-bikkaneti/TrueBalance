using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-216 through the real HTTP host: a saved template can be corrected, keeps its fingerprint, and
/// the paper in that layout is re-read. BG-211 and BG-215 ride along here because they are the same
/// kind of change: what the screen is handed.
/// </summary>
public sealed class TemplateFixRouteTests : IDisposable
{
    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        01/10/2026,Office supplies,-500.00,695.50
        """;

    private const string TotalsRowCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        Totals,,-500.00,695.50
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-template-fix",
        Guid.NewGuid().ToString("N"));

    public TemplateFixRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static Dictionary<string, object?> Map(int date, int description, int amount) => new()
    {
        ["date"] = new { column = date },
        ["description"] = new { column = description },
        ["amount"] = new { column = amount }
    };

    private static object Options() => new
    {
        dateStyle = "MM/dd/yyyy",
        amountLayout = "Signed",
        debitsCarryMinus = false,
        moneyInMarker = (string?)null,
        moneyOutMarker = (string?)null,
        balanceMeaning = "FromAccountType"
    };

    [Fact]
    public async Task A_saved_template_can_be_corrected_when_a_statement_reads_wrong()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(StatementCsv, "january.csv");

        // The wrong map a person can save: the description column mapped as the date.
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake wrong layout",
            fieldMap = Map(1, 1, 2),
            options = Options()
        });

        var templateId = (await host.GetAsync("/api/templates")).EnumerateArray().Single().GetProperty("id").GetGuid();

        // The screen opens the saved template and the paper in its layout.
        var fix = await host.GetAsync($"/api/templates/{templateId}");
        Assert.Equal("Fake wrong layout", fix.GetProperty("name").GetString());
        Assert.Equal(1, fix.GetProperty("fieldMap").GetProperty("date").GetProperty("column").GetInt32());
        var papers = fix.GetProperty("papers").EnumerateArray().ToList();
        Assert.Single(papers);
        Assert.Equal(paper, papers[0].GetProperty("id").GetGuid());

        // The correction runs the save path's own rule, so a map that still misses a needed column is refused.
        var refused = await host.PutResponseAsync($"/api/templates/{templateId}", new
        {
            fieldMap = new Dictionary<string, object?> { ["date"] = new { column = 0 } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Map the description column first.", await TestHost.BodyAsync(refused));

        // The corrected map is saved, keeps the template matching this paper, and the paper re-reads.
        var corrected = await host.PutAsync($"/api/templates/{templateId}", new { fieldMap = Map(0, 1, 2) });
        Assert.Equal(0, corrected.GetProperty("fieldMap").GetProperty("date").GetProperty("column").GetInt32());
        Assert.Equal(paper, corrected.GetProperty("paperId").GetGuid());

        var review = await host.GetAsync($"/api/papers/{paper}/review");
        Assert.Equal(3, review.GetProperty("records").GetArrayLength());
        Assert.Empty(review.GetProperty("notRead").EnumerateArray());
    }

    [Fact]
    public async Task A_corrected_template_keeps_its_fingerprint_so_the_next_paper_in_that_layout_matches()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var first = await host.UploadAsync(StatementCsv, "january.csv");
        await host.SaveStatementTemplateAsync(first);
        var templateId = (await host.GetAsync("/api/templates")).EnumerateArray().Single().GetProperty("id").GetGuid();

        await host.PutAsync($"/api/templates/{templateId}", new { fieldMap = Map(0, 1, 2) });

        // A second statement in the same layout still matches without a new confirm: the fingerprint
        // reads the headers, and the correction did not change them.
        var february = await host.UploadAsync(
            StatementCsv.Replace("01/", "02/", StringComparison.Ordinal), "february.csv");
        await host.PostAsync($"/api/papers/{february}/kind", new { kindId = "statement" });

        var row = (await host.GetAsync("/api/papers")).EnumerateArray()
            .Single(r => r.GetProperty("id").GetGuid() == february);
        Assert.Equal("done", row.GetProperty("layout").GetString());
        Assert.Equal("Fake layout", row.GetProperty("matchedTemplateName").GetString());
        Assert.Single((await host.GetAsync("/api/templates")).EnumerateArray());
    }

    [Fact]
    public async Task The_inbox_row_carries_the_kind_the_person_confirmed()
    {
        // BG-211: the kind is stored on the paper, so a paper reopened with no template still shows it.
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });

        var row = (await host.GetAsync("/api/papers")).EnumerateArray()
            .Single(r => r.GetProperty("id").GetGuid() == paper);

        Assert.Equal("statement", row.GetProperty("kindId").GetString());
        Assert.Null(row.GetProperty("matchedTemplateName").GetString());
    }

    [Fact]
    public async Task The_review_lists_the_line_it_could_not_read_instead_of_failing_the_paper()
    {
        // BG-215: a totals row at the tail is left out and listed, with its masked text, so a person
        // sees what was not read instead of the whole statement refusing.
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync(TotalsRowCsv, "january-totals.csv");
        await host.SaveStatementTemplateAsync(paper);

        var review = await host.GetAsync($"/api/papers/{paper}/review");

        Assert.Equal(2, review.GetProperty("records").GetArrayLength());
        var notRead = review.GetProperty("notRead").EnumerateArray().ToList();
        var line = Assert.Single(notRead);
        Assert.Contains("Totals", line.GetProperty("text").GetString());
        Assert.Equal(4, line.GetProperty("row").GetInt32());
    }
}
