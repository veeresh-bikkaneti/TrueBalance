using System.Text.Json;
using Infrastructure.TaxMaps;

namespace TrueBalance.Tests;

public class TaxMapTests
{
    private static readonly (string Chart, string MapFile)[] ChartMaps =
    {
        ("sole-proprietor", "schedule-c-2026.json"),
        ("s-corporation", "1120s-2026.json"),
        ("household", "household.json"),
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("tax-maps folder not found above the test output.");
    }

    private static string MapPath(string file) => Path.Combine(RepoRoot(), "tax-maps", file);

    private static string SeedPath(string chart) => Path.Combine(RepoRoot(), "OfflineCPA", "src", "Infrastructure", "Seed", $"{chart}.json");

    [Theory]
    [MemberData(nameof(ChartMapPairs))]
    public void Every_seeded_account_maps_to_a_valid_line(string chart, string mapFile)
    {
        using var seed = JsonDocument.Parse(File.ReadAllText(SeedPath(chart)));
        using var map = JsonDocument.Parse(File.ReadAllText(MapPath(mapFile)));

        var lineIds = map.RootElement.GetProperty("lines").EnumerateArray()
            .Select(line => line.GetProperty("id").GetString())
            .ToHashSet();
        var accounts = map.RootElement.GetProperty("accounts");

        foreach (var account in seed.RootElement.GetProperty("accounts").EnumerateArray())
        {
            var code = account.GetProperty("code").GetString()!;
            Assert.True(accounts.TryGetProperty(code, out var lineId), $"{chart} account {code} has no entry in {mapFile}.");
            Assert.Equal(lineId.GetString(), account.GetProperty("taxLineId").GetString());
            Assert.Contains(lineId.GetString(), lineIds);
        }
    }

    // CI runs this on its own (--filter Category=TaxMapSchema). It reads every map file in tax-maps/.
    [Fact]
    [Trait("Category", "TaxMapSchema")]
    public void Every_tax_map_file_passes_the_schema_check()
    {
        var directory = Environment.GetEnvironmentVariable("TAX_MAPS_DIR") ?? Path.Combine(RepoRoot(), "tax-maps");
        var files = Directory.GetFiles(directory, "*.json");

        Assert.NotEmpty(files);
        Assert.All(files, file =>
        {
            using var map = JsonDocument.Parse(File.ReadAllText(file));
            var errors = TaxMapValidator.Validate(map.RootElement);
            Assert.True(errors.Count == 0, $"{Path.GetFileName(file)}: {string.Join(" ", errors)}");
        });
    }

    // SC1b council decisions: the 2026 Schedule C labels word-for-word, line 6 added in form
    // order, and the computed lines 3/5/7/28/29 kept code-side (not in the map).
    [Fact]
    public void Schedule_c_2026_map_carries_the_council_labels_and_line_6()
    {
        using var map = JsonDocument.Parse(File.ReadAllText(MapPath("schedule-c-2026.json")));
        var lines = map.RootElement.GetProperty("lines").EnumerateArray().ToList();
        var ids = lines.Select(l => l.GetProperty("id").GetString()!).ToList();
        var labels = lines.ToDictionary(l => l.GetProperty("id").GetString()!, l => l.GetProperty("label").GetString()!);

        Assert.Equal("Line 2: Returns and allowances", labels["SCHC-2"]);
        Assert.Equal("Line 6: Other income, including federal and state gasoline or fuel tax credit or refund", labels["SCHC-6"]);
        Assert.Equal("Line 4: Cost of goods sold", labels["SCHC-COGS"]);
        Assert.Equal("Line 13: Depreciation and section 179 expense deduction (not included in Part III)", labels["SCHC-13"]);
        Assert.Equal("Line 16a: Mortgage (paid to banks, etc.)", labels["SCHC-16A"]);
        Assert.Equal("Line 16b: Vehicle loan", labels["SCHC-16B"]);
        Assert.Equal("Line 16c: Other", labels["SCHC-16C"]);
        Assert.Equal("Line 22: Supplies (not included in Part III)", labels["SCHC-22"]);
        Assert.Equal("Line 26: Wages (less employment credits)", labels["SCHC-26"]);
        Assert.Equal("Line 27a: Energy efficient commercial buildings deduction (attach Form 7205)", labels["SCHC-27A"]);
        Assert.Equal("Line 27b: Other expenses (from line 48)", labels["SCHC-27B"]);

        // Line 6 sits in form order: after the line 4 (COGS) entry, before line 8.
        Assert.True(ids.IndexOf("SCHC-6") > ids.IndexOf("SCHC-COGS"), "line 6 follows line 4 in the map order");
        Assert.True(ids.IndexOf("SCHC-6") < ids.IndexOf("SCHC-8"), "line 6 precedes line 8 in the map order");

        // The computed lines stay code-side; only real form lines with their own accounts live here.
        foreach (var computed in new[] { "SCHC-3", "SCHC-5", "SCHC-7", "SCHC-28", "SCHC-29" })
        {
            Assert.DoesNotContain(computed, ids);
        }

        // The seeded other-income account maps to line 6.
        Assert.Equal("SCHC-6", map.RootElement.GetProperty("accounts").GetProperty("4100").GetString());
    }

    [Fact]
    public void Schema_check_fails_on_broken_map()
    {
        const string broken = """
        {
          "form": "Schedule C (Form 1040)",
          "taxYear": 2026,
          "chart": "sole-proprietor",
          "sources": [],
          "lines": [ { "id": "SCHC-1", "label": "Gross receipts", "confidence": "Moderate 1/1" } ],
          "accounts": { "4000": "SCHC-99" }
        }
        """;
        using var map = JsonDocument.Parse(broken);

        var errors = TaxMapValidator.Validate(map.RootElement);

        Assert.Contains(errors, e => e.Contains("sources"));
        Assert.Contains(errors, e => e.Contains("SCHC-99"));
    }

    public static IEnumerable<object[]> ChartMapPairs() => ChartMaps.Select(p => new object[] { p.Chart, p.MapFile });
}
