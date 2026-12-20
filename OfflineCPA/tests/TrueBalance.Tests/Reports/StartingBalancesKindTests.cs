using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// TD-087: Owner Equity 3000 carries its own account kind, "starting balances", so the Schedule C
/// left-out list says "Starting balances you entered - not income" instead of "Not sure what this is".
/// Fresh books get it from the seeded chart; existing books get it from the migration backfill.
/// </summary>
public sealed class StartingBalancesKindTests : IDisposable
{
    private const string StartingBalancesLabel = "Starting balances you entered - not income";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-starting-balances", Guid.NewGuid().ToString("N"));

    public StartingBalancesKindTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Fresh_sole_proprietor_books_label_owner_equity_as_starting_balances()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var map = await host.GetAsync("/api/reports/schedule-c-map?year=2026&format=json");
        var rows = map.GetProperty("report").GetProperty("rows").EnumerateArray().ToList();

        string Cell(System.Text.Json.JsonElement r, int index) => r[index].GetString() ?? string.Empty;

        var starting = Assert.Single(rows,
            r => r[6].GetString() == "Excluded on purpose" && Cell(r, 3) == StartingBalancesLabel);
        // Fresh books have nothing posted to 3000, so its own excluded row reads "none found".
        Assert.Equal("none found", Cell(starting, 4));

        // Nothing lands on the not-sure row any more, and 3000 never appears as its own excluded row.
        var notSure = Assert.Single(rows,
            r => r[6].GetString() == "Excluded on purpose" && Cell(r, 3) == "Not sure what this is - not on Schedule C");
        Assert.Equal("none found", Cell(notSure, 4));
        Assert.DoesNotContain(rows, r => r[6].GetString() == "Excluded on purpose" && Cell(r, 0) == "3000");
    }

    /// <summary>
    /// The migrated-books half: the shipped backfill statement, run against an Accounts table that
    /// predates it, relabels account 3000 and leaves every other row alone.
    /// </summary>
    [Fact]
    public async Task Shipped_backfill_relabels_account_3000_on_an_older_books_table()
    {
        var statement = await ShippedBackfillSqlAsync();

        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using (var create = connection.CreateCommand())
        {
            create.CommandText = """
                CREATE TABLE "Accounts" ("Id" INTEGER NOT NULL PRIMARY KEY, "Code" TEXT NOT NULL, "Kind" INTEGER NULL);
                INSERT INTO "Accounts" ("Id", "Code", "Kind") VALUES (1, '3000', NULL);
                INSERT INTO "Accounts" ("Id", "Code", "Kind") VALUES (2, '3100', NULL);
                INSERT INTO "Accounts" ("Id", "Code", "Kind") VALUES (3, '1000', 0);
                """;
            await create.ExecuteNonQueryAsync();
        }

        await using (var backfill = connection.CreateCommand())
        {
            backfill.CommandText = statement;
            await backfill.ExecuteNonQueryAsync();
        }

        await using var read = connection.CreateCommand();
        read.CommandText = "SELECT \"Id\", \"Kind\" FROM \"Accounts\" ORDER BY \"Id\";";
        await using var reader = await read.ExecuteReaderAsync();
        var kinds = new Dictionary<long, long?>();
        while (await reader.ReadAsync())
            kinds[reader.GetInt64(0)] = reader.IsDBNull(1) ? null : reader.GetInt64(1);

        // 12 is AccountKind.StartingBalances, appended last so stored ordinals keep their meaning.
        Assert.Equal(12, kinds[1]);
        Assert.Null(kinds[2]);
        Assert.Equal(0, kinds[3]);
    }

    /// <summary>Reads the backfill statement out of the migration that ships it, so the test cannot drift from it.</summary>
    private static async Task<string> ShippedBackfillSqlAsync()
    {
        var migration = Path.Combine("src", "Infrastructure", "Migrations");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "OfflineCPA", "src")))
            root = root.Parent;
        Assert.NotNull(root);

        var folder = Directory.GetDirectories(root!.FullName, "OfflineCPA", SearchOption.TopDirectoryOnly)
            .Select(d => Path.Combine(d, migration))
            .Single(Directory.Exists);
        var file = Directory.GetFiles(folder, "*_PaperLeftOut.cs").Single();
        var text = await File.ReadAllTextAsync(file);

        const string marker = "migrationBuilder.Sql(";
        var start = text.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, "the migration carries no backfill statement");
        start += marker.Length;
        var end = text.IndexOf(");", start, StringComparison.Ordinal);
        var literal = text[start..end].Trim();

        // The migration holds a C# string literal; the test runs the statement inside it.
        Assert.StartsWith("\"UPDATE", literal, StringComparison.Ordinal);
        return literal[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal);
    }
}
