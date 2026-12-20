using System.Text.Json;
using Backend.Hosting;
using Domain.Entities;
using Domain.Enums;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TrueBalance.Tests.Contract;

/// <summary>
/// BG-134: the backend serialized enums as PascalCase strings (Done, NeedsYou, Csv) or as numbers
/// while the frontend compared camelCase (done, needsYou, csv) and its tests mocked camelCase, so CI
/// stayed green while the paper inbox was dead. The policy is now set once, in BackendHost.Build:
/// every enum on the wire is a camelCase string. These tests hold that contract two ways: the real
/// host serializer must produce exactly the values in the shared fixture the frontend tests import
/// (frontend/src/shared/wire-enums.json), and the real routes must answer those values over HTTP.
/// </summary>
public sealed class WireEnumContractTests : IDisposable
{
    private readonly string _root;

    public WireEnumContractTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "truebalance-wire-contract", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    /// <summary>The wire enums, listed here so a new enum on the wire cannot slip past this gate.</summary>
    private static readonly (string Name, Type Enum)[] WireEnums =
    {
        ("PaperStageState", typeof(PaperStageState)),
        ("PaperFormat", typeof(PaperFormat)),
        ("AmountLayout", typeof(AmountLayout)),
        ("BalanceCheck", typeof(BalanceCheck)),
        ("BalanceMeaning", typeof(BalanceMeaning)),
        ("PaidBy", typeof(PaidBy)),
        ("ImportBatchStatus", typeof(ImportBatchStatus)),
        ("StagedRowStatus", typeof(StagedRowStatus)),
        ("ExpenseStatus", typeof(ExpenseStatus)),
        ("PaidWith", typeof(PaidWith)),
        ("PersonalCardChoice", typeof(PersonalCardChoice)),
        ("JournalEntryStatus", typeof(JournalEntryStatus)),
        ("AccountType", typeof(AccountType)),
        ("AccountKind", typeof(AccountKind)),
        ("PaperCheckStatus", typeof(Application.Papers.Ports.PaperCheckStatus)),
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Repo root not found above the test output.");
    }

    private static JsonElement Fixture()
    {
        var path = Path.Combine(RepoRoot(), "OfflineCPA", "frontend", "src", "shared", "wire-enums.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone();
    }

    [Fact]
    public void The_real_host_serializer_produces_exactly_the_shared_fixture_values()
    {
        var args = new[] { "--contentRoot", _root, "--ConnectionStrings:DefaultConnection=" };
        var app = BackendHost.Build(args, HostMode.Server, dataFolder: null);
        var options = app.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        var fixture = Fixture();

        foreach (var (name, enumType) in WireEnums)
        {
            Assert.True(fixture.TryGetProperty(name, out var expected),
                $"wire-enums.json has no entry for {name}; add one or the frontend mocks can drift again");
            var values = Enum.GetValues(enumType).Cast<object>().ToArray();
            Assert.Equal(values.Length, expected.GetArrayLength());
            for (var i = 0; i < values.Length; i++)
            {
                var json = JsonSerializer.Serialize(values[i], options);
                Assert.Equal($"\"{expected[i].GetString()}\"", json);
            }
        }
    }

    [Fact]
    public async Task The_paper_inbox_and_import_routes_answer_camelCase_enums_over_HTTP()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync("Date,Description,Amount\n01/02/2026,Coffee shop,-4.50\n", "statement.csv");

        // The BG-134 repro: the inbox row the screen clicks must carry the camelCase stages it compares.
        var papers = await host.GetAsync("/api/papers");
        var row = papers.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == paper);
        Assert.Equal("csv", row.GetProperty("format").GetString());
        Assert.Equal("needsYou", row.GetProperty("identify").GetString());
        foreach (var stage in new[] { "read", "mask", "identify", "layout", "ready" })
        {
            var value = row.GetProperty(stage).GetString();
            Assert.Contains(value, new[] { "notReached", "done", "needsYou", "failed" });
        }

        var bank = await host.FirstAccountAsync("asset");
        var batch = await host.AddStatementAsync(paper, bank);
        var batches = await host.GetAsync("/api/imports");
        Assert.Equal("staged", batches.EnumerateArray().Single(b => b.GetProperty("id").GetGuid() == batch)
            .GetProperty("status").GetString());
        var rows = await host.GetAsync($"/api/imports/{batch}/rows");
        Assert.All(rows.EnumerateArray(), r => Assert.Equal("pending", r.GetProperty("row").GetProperty("status").GetString()));

        var accounts = await host.GetAsync("/api/ledger/accounts");
        Assert.All(accounts.EnumerateArray(), a => Assert.Contains(a.GetProperty("type").GetString(),
            new[] { "asset", "liability", "equity", "revenue", "expense" }));
    }
}
