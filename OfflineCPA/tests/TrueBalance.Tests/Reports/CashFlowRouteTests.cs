using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-246 evidence, through the real host from fresh books: the dedicated cash-flow
/// endpoint answers the panel's request shape (from/to) with 200 and the CashFlowResult
/// shape, and it also answers the generic report shape (year + format=json) with 200 and
/// that same CashFlowResult shape — which is what poisoned the old Reports tab, whose
/// generic effect stored it as a ReportResult and then read report.report.rows off
/// undefined. The server was never the failure; the screen tests in
/// ReportsScreenCashFlow.test.tsx hold the frontend half.
/// </summary>
public sealed class CashFlowRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-cashflow-route",
        Guid.NewGuid().ToString("N"));

    public CashFlowRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task The_panel_request_shape_answers_200_with_the_cash_flow_result_on_fresh_books()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var response = await host.GetResponseAsync("/api/reports/cash-flow?from=2026-01-01&to=2026-12-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await TestHost.BodyAsync(response));
        var root = doc.RootElement;
        Assert.Equal("2026-01-01", root.GetProperty("from").GetString());
        Assert.Equal("2026-12-31", root.GetProperty("to").GetString());
        Assert.True(root.GetProperty("tiesOut").GetBoolean());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("lines").ValueKind);
    }

    [Fact]
    public async Task The_generic_report_shape_also_answers_the_cash_flow_result_not_a_report_result()
    {
        await using var host = await TestHost.OpenAsync(_root);

        // Exactly what the old generic effect sent; the dedicated endpoint wins the route
        // and answers its own shape, which the old screen misread as a ReportResult.
        var response = await host.GetResponseAsync("/api/reports/cash-flow?year=2026&format=json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await TestHost.BodyAsync(response));
        Assert.Equal(JsonValueKind.Array, doc.RootElement.GetProperty("lines").ValueKind);
        Assert.False(doc.RootElement.TryGetProperty("report", out _));
    }
}
