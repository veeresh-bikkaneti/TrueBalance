using System.Net;
using Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Imports;

/// <summary>
/// BG-244 through the real HTTP host from fresh seeded books: a staged paper batch whose single
/// Amount column carries no signs asks for the direction at Sort, and the picked direction
/// restates the staged rows so a money-out pick posts Dr the category and Cr the bank account.
/// </summary>
public sealed class StagedDirectionRouteTests : IDisposable
{
    // The round-13 text-layer shape: every amount positive, no sign anywhere, no balance column.
    private const string UnsignedCsv = """
        Date,Description,Amount
        02/03/2026,Fernwood,75.00
        02/11/2026,Fernwood,20.00
        02/25/2026,Quillmart,55.00
        """;

    private const string SignedCsv = """
        Date,Description,Amount
        02/03/2026,Fernwood,-75.00
        02/11/2026,Fernwood,20.00
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-staged-direction",
        Guid.NewGuid().ToString("N"));

    public StagedDirectionRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static async Task<Guid> AccountByCodeAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    /// <summary>A statement paper taken all the way to a staged batch, and the batch id back.</summary>
    private static async Task<Guid> StageBatchAsync(TestHost host, string csv, string fileName)
    {
        var paper = await host.UploadAsync(csv, fileName);
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 },
                ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 }
            },
            options = (object?)null
        });
        var bank = await AccountByCodeAsync(host, "1000");
        var added = await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });
        return added.GetProperty("batchId").GetGuid();
    }

    private static async Task<decimal[]> RowAmountsAsync(TestHost host, Guid batchId)
        => (await host.GetAsync($"/api/imports/{batchId}/rows")).EnumerateArray()
            .OrderBy(e => e.GetProperty("row").GetProperty("rowNumber").GetInt32())
            .Select(e => e.GetProperty("row").GetProperty("amount").GetDecimal())
            .ToArray();

    [Fact]
    public async Task An_unsigned_staged_column_asks_for_the_direction_and_the_pick_restates_the_rows()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var batchId = await StageBatchAsync(host, UnsignedCsv, "p1-text-layer.csv");

        // The staged rows first read every line as money in, with no warning anywhere.
        Assert.Equal(new[] { 75.00m, 20.00m, 55.00m }, await RowAmountsAsync(host, batchId));

        var direction = await host.GetAsync($"/api/imports/{batchId}/amount-direction");
        Assert.True(direction.GetProperty("applies").GetBoolean());
        Assert.Equal("MoneyIn", direction.GetProperty("direction").GetString());

        // Picking "All money out" restates the staged rows; the pick is idempotent.
        await host.PostAsync($"/api/imports/{batchId}/amount-direction", new { choice = "out" });
        Assert.Equal(new[] { -75.00m, -20.00m, -55.00m }, await RowAmountsAsync(host, batchId));
        await host.PostAsync($"/api/imports/{batchId}/amount-direction", new { choice = "out" });
        Assert.Equal(new[] { -75.00m, -20.00m, -55.00m }, await RowAmountsAsync(host, batchId));

        // Posting the first row then puts the money out: Dr 5800 Supplies, Cr 1000 Checking.
        var supplies = await AccountByCodeAsync(host, "5800");
        var checking = await AccountByCodeAsync(host, "1000");
        var rows = await host.GetAsync($"/api/imports/{batchId}/rows");
        var rowId = rows.EnumerateArray().First()
            .GetProperty("row").GetProperty("id").GetGuid();
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies });

        var lines = await host.WithServicesAsync(sp =>
        {
            var db = sp.GetRequiredService<OfflineCPADbContext>();
            var entryId = db.StagedRows.Single(r => r.Id == rowId).JournalEntryId!.Value;
            return Task.FromResult(db.Postings.Where(p => p.JournalEntryId == entryId).ToList()
                .Select(p => (p.AccountId, p.Amount)).ToList());
        });
        Assert.Contains((supplies, 75.00m), lines);
        Assert.Contains((checking, -75.00m), lines);
    }

    [Fact]
    public async Task A_column_that_carries_its_own_signs_asks_for_nothing()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var batchId = await StageBatchAsync(host, SignedCsv, "signed.csv");

        var direction = await host.GetAsync($"/api/imports/{batchId}/amount-direction");
        Assert.False(direction.GetProperty("applies").GetBoolean());

        var refused = await host.PostResponseAsync($"/api/imports/{batchId}/amount-direction", new { choice = "out" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(new[] { -75.00m, 20.00m }, await RowAmountsAsync(host, batchId));
    }

    [Fact]
    public async Task The_signs_are_correct_keeps_the_rows_and_an_unknown_choice_is_refused()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var batchId = await StageBatchAsync(host, UnsignedCsv, "p1-text-layer.csv");

        var refused = await host.PostResponseAsync($"/api/imports/{batchId}/amount-direction", new { choice = "sideways" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        await host.PostAsync($"/api/imports/{batchId}/amount-direction", new { choice = "kept" });
        Assert.Equal(new[] { 75.00m, 20.00m, 55.00m }, await RowAmountsAsync(host, batchId));
    }

    [Fact]
    public async Task A_batch_with_a_posted_row_refuses_a_direction_change()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var batchId = await StageBatchAsync(host, UnsignedCsv, "p1-text-layer.csv");
        var supplies = await AccountByCodeAsync(host, "5800");
        var rows = await host.GetAsync($"/api/imports/{batchId}/rows");
        var rowId = rows.EnumerateArray().First().GetProperty("row").GetProperty("id").GetGuid();
        await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = supplies, reviewed = true });

        var refused = await host.PostResponseAsync($"/api/imports/{batchId}/amount-direction", new { choice = "out" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Reverse the posted entries from this batch first.",
            await TestHost.BodyAsync(refused), StringComparison.Ordinal);
    }
}
