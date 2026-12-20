using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-171 round 3, through the real HTTP host from fresh seeded books: a $50 fine posted to the
/// seeded 6900 "Not deductible (fines, penalties, personal)" account (Expense / SCHC-NONE) must
/// leave the Schedule C form lines untouched and show up in the tie-out under "Take out items not
/// on Schedule C", with the tie-out difference at 0.00 (IRC 162(f): fines and penalties are not
/// deductible).
/// </summary>
public sealed class ScheduleCFineRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-schedule-c-fine", Guid.NewGuid().ToString("N"));

    public ScheduleCFineRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // Row shape: [Account, Account name, Tax line, Line label, Recorded, Deductible, Section].
    private static string Cell(System.Text.Json.JsonElement row, int index) => row[index].GetString() ?? string.Empty;

    [Fact]
    public async Task Fine_on_6900_leaves_line_27_unchanged_and_tie_out_zero()
    {
        await using var host = await TestHost.OpenAsync(_root);

        // 6900 exists in the seeded chart.
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var fine = accounts.EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == "6900");
        Assert.True(fine.ValueKind != System.Text.Json.JsonValueKind.Undefined, "Account 6900 is not in the seeded chart.");
        var fineId = fine.GetProperty("accountId").GetGuid();
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        // Post the $50 fine.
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

        // Line 27 is untouched: neither 27a nor 27b carries the $50, and total expenses (line 28)
        // stay at 0.00 — the fine is not deducted on the form.
        foreach (var lineId in new[] { "SCHC-27A", "SCHC-27B" })
        {
            var line = rows.Single(r => Cell(r, 2) == lineId);
            Assert.Equal(string.Empty, Cell(line, 4));
        }
        var line28 = rows.Single(r => Cell(r, 2) == "SCHC-28");
        Assert.Equal("0.00", Cell(line28, 4));

        // The tie-out takes the $50 out under "Take out items not on Schedule C" and names 6900.
        var takeOut = rows.Single(r => Cell(r, 3) == "Take out items not on Schedule C (not deductible)");
        Assert.Equal("50.00", Cell(takeOut, 4));
        var fineRow = rows.Single(r => Cell(r, 0) == "6900" && Cell(r, 6) == "Tie-out");
        Assert.Equal("50.00", Cell(fineRow, 4));
        Assert.Equal("SCHC-NONE", Cell(fineRow, 2));

        // And the tie-out closes: both line 29 paths agree and the difference is zero.
        var perTieOut = rows.Single(r => Cell(r, 3) == "Line 29 per this tie-out");
        var perForm = rows.Single(r => Cell(r, 3) == "Line 29 on the report above (form path)");
        Assert.Equal(Cell(perForm, 4), Cell(perTieOut, 4));
        var difference = rows.Single(r => Cell(r, 3) == "Difference");
        Assert.Equal("0.00", Cell(difference, 4));
    }
}
