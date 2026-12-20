using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-195 round 4, through the real HTTP host from fresh seeded books: the Schedule C tie-out
/// sentence names every adjustment the tie-out table shows. With a meals add-back and a
/// not-deductible fine on 6900 (SCHC-NONE), the sentence must mention both — not just meals
/// and unmapped accounts. Built from the same numbers as the table rows.
/// </summary>
public sealed class ScheduleCTieOutSentenceRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-tieout-sentence", Guid.NewGuid().ToString("N"));

    public ScheduleCTieOutSentenceRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static string Cell(System.Text.Json.JsonElement row, int index) => row[index].GetString() ?? string.Empty;

    [Fact]
    public async Task Tie_out_sentence_names_the_not_deductible_take_out()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var accounts = await host.GetAsync("/api/ledger/accounts");
        var fine = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "6900");
        var fineId = fine.GetProperty("accountId").GetGuid();
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        // Post the $50 fine on 6900 (SCHC-NONE — not deductible).
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-02-10",
            memo = "City parking ticket",
            lines = new[]
            {
                new { accountId = fineId, amount = 50.00m },
                new { accountId = bank, amount = -50.00m },
            },
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");

        var map = await host.GetAsync("/api/reports/schedule-c-map?year=2026&format=json");
        var rows = map.GetProperty("report").GetProperty("rows").EnumerateArray().ToList();

        // The tie-out sentence row: section "Tie-out", no account code, no amount.
        var sentence = rows.First(r => Cell(r, 6) == "Tie-out" && Cell(r, 0) == "" && Cell(r, 4) == "")
            .EnumerateArray().Select(e => e.GetString() ?? "").ToList();
        var sentenceText = sentence[3];

        // BG-195: the sentence names the not-on-Schedule-C take-out, not just meals/unmapped.
        Assert.Contains("not on Schedule C", sentenceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("50.00", sentenceText);

        // And the table still shows the take-out step with the same amount.
        var takeOut = rows.Single(r => Cell(r, 3) == "Take out items not on Schedule C (not deductible)");
        Assert.Equal("50.00", Cell(takeOut, 4));
    }
}
