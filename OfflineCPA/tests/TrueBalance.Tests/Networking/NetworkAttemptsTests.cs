using System.Net.Http.Json;
using System.Text.Json;

using Application.Interfaces;
using Application.Ledger;
using Application.Networking;

using Backend.Endpoints;

using Domain.Entities;
using Domain.Enums;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Networking;

public class NetworkAttemptsTests
{
    private static InMemoryLedgerStore SeedStore(params NetworkGateAttempt[] attempts)
    {
        var store = new InMemoryLedgerStore();
        var log = new LedgerNetworkAttemptLog(store);
        foreach (var attempt in attempts)
        {
            log.AppendAsync(attempt, "local").GetAwaiter().GetResult();
        }

        return store;
    }

    private static NetworkGateAttempt Attempt(string adapter, string host, bool allowed, DateTime at)
        => new(adapter, host, allowed, at);

    [Fact]
    public async Task Empty_log_returns_the_empty_list_and_zero_counts()
    {
        var store = SeedStore();
        var result = await new GetNetworkAttempts(store).HandleAsync(null);

        Assert.Empty(result.Attempts);
        Assert.Equal(0, result.Blocked);
        Assert.Equal(0, result.Allowed);
    }

    [Fact]
    public async Task Attempts_come_back_newest_first_with_adapter_host_and_result()
    {
        var t = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var store = SeedStore(
            Attempt("weather", "api.example.com", false, t),
            Attempt("maps", "tiles.example.org", true, t.AddHours(2)),
            Attempt("weather", "api.example.com", false, t.AddHours(1)));

        var result = await new GetNetworkAttempts(store).HandleAsync(null);

        Assert.Equal(3, result.Attempts.Count);
        Assert.Equal(new[] { "tiles.example.org", "api.example.com", "api.example.com" },
            result.Attempts.Select(a => a.Host).ToArray());
        Assert.Equal("maps", result.Attempts[0].Adapter);
        Assert.True(result.Attempts[0].Allowed);
        Assert.Equal(2, result.Blocked);
        Assert.Equal(1, result.Allowed);
    }

    [Fact]
    public async Task Take_caps_at_1000_and_defaults_to_200()
    {
        var t = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var many = Enumerable.Range(0, 1005)
            .Select(i => Attempt("weather", "api.example.com", false, t.AddMinutes(i)))
            .ToArray();
        var store = SeedStore(many);
        var query = new GetNetworkAttempts(store);

        Assert.Equal(200, (await query.HandleAsync(null)).Attempts.Count);
        Assert.Equal(200, (await query.HandleAsync(0)).Attempts.Count);
        Assert.Equal(1000, (await query.HandleAsync(5000)).Attempts.Count);
        Assert.Equal(5, (await query.HandleAsync(5)).Attempts.Count);
    }

    [Fact]
    public async Task Counts_cover_every_attempt_not_just_the_returned_rows()
    {
        var t = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var many = Enumerable.Range(0, 1005)
            .Select(i => Attempt("weather", "api.example.com", false, t.AddMinutes(i)))
            .Concat(new[] { Attempt("maps", "tiles.example.org", true, t.AddHours(100)) })
            .ToArray();
        var store = SeedStore(many);

        var result = await new GetNetworkAttempts(store).HandleAsync(10);

        Assert.Equal(10, result.Attempts.Count);
        Assert.Equal(1005, result.Blocked);
        Assert.Equal(1, result.Allowed);
    }

    [Fact]
    public async Task A_row_holding_more_than_adapter_and_host_is_stripped_to_adapter_and_host()
    {
        var t = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var store = SeedStore();
        // A legacy or tampered row with extra text after the host: only adapter + host may surface.
        var row = LedgerAuditRecord.For(LedgerAction.NetworkGateDenied, "NetworkGateDenied",
            "local", t, details: "network denied: weather api.example.com/path?secret=1 extra");
        store.AppendAuditAsync(row).GetAwaiter().GetResult();
        store.SaveChangesAsync().GetAwaiter().GetResult();

        var result = await new GetNetworkAttempts(store).HandleAsync(null);

        var a = Assert.Single(result.Attempts);
        Assert.Equal("weather", a.Adapter);
        Assert.Equal("api.example.com", a.Host);
        Assert.False(a.Allowed);
    }

    [Fact]
    public async Task A_row_that_is_not_a_gate_row_is_skipped()
    {
        var t = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var store = SeedStore(Attempt("weather", "api.example.com", false, t));
        store.AppendAuditAsync(LedgerAuditRecord.For(LedgerAction.Posted, "EntryPosted",
            "local", t, details: "entry posted")).GetAwaiter().GetResult();
        store.SaveChangesAsync().GetAwaiter().GetResult();

        var result = await new GetNetworkAttempts(store).HandleAsync(null);

        Assert.Single(result.Attempts);
    }

    [Fact]
    public async Task Route_returns_attempts_newest_first_with_counts_and_host_only()
    {
        var t = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var store = SeedStore(
            Attempt("weather", "api.example.com", false, t),
            Attempt("maps", "tiles.example.org", true, t.AddHours(1)));

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<ILedgerStore>(store);
        // Same stubs EndpointModuleTests registers so every module's handler parameters infer as services.
        builder.Services.AddSingleton<IChartOfAccountsSeeder>(_ => throw new NotSupportedException());
        builder.Services.AddSingleton<IPiiMasker>(new TrueBalance.Tests.Pii.MaskingPiiMasker());
        builder.Services.AddSingleton<IReportExporter>(_ => throw new NotSupportedException());
        builder.Services.AddSingleton<IExportFileWriter>(_ => throw new NotSupportedException());
        builder.Services.AddSingleton<ICpaPacketExporter>(_ => throw new NotSupportedException());
        builder.Services.AddSingleton<IBookSettingsStore>(_ => throw new NotSupportedException());
        builder.Services.AddDbContext<Infrastructure.Data.OfflineCPADbContext>(o =>
            o.UseInMemoryDatabase("network-attempts"));
        builder.Services.AddEndpointModules();
        await using var app = builder.Build();
        app.MapEndpointModules();
        await app.StartAsync();
        using var client = app.GetTestClient();

        using var doc = await (await client.GetAsync("/api/network/attempts?take=200")).Content
            .ReadFromJsonAsync<JsonDocument>();
        var root = doc!.RootElement;
        Assert.Equal(1, root.GetProperty("blocked").GetInt32());
        Assert.Equal(1, root.GetProperty("allowed").GetInt32());
        var attempts = root.GetProperty("attempts");
        Assert.Equal(2, attempts.GetArrayLength());
        Assert.Equal("tiles.example.org", attempts[0].GetProperty("host").GetString());
        Assert.Equal("allowed", attempts[0].GetProperty("result").GetString());
        Assert.Equal("maps", attempts[0].GetProperty("adapter").GetString());
        Assert.Equal("api.example.com", attempts[1].GetProperty("host").GetString());
        Assert.Equal("blocked", attempts[1].GetProperty("result").GetString());
        // Host only: no path, query or full URL anywhere in the payload.
        var json = root.GetRawText();
        Assert.DoesNotContain("http", json);
        Assert.DoesNotContain("/", json.Replace("api.example.com", "").Replace("tiles.example.org", ""));

        using var capped = await (await client.GetAsync("/api/network/attempts?take=1")).Content
            .ReadFromJsonAsync<JsonDocument>();
        Assert.Equal(1, capped!.RootElement.GetProperty("attempts").GetArrayLength());
    }
}
