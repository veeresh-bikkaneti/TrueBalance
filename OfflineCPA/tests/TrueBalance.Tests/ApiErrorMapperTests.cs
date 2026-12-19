using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Interfaces;
using Application.Ledger;
using Backend.Endpoints;
using Domain.Ledger;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests;

/// <summary>
/// BG-157: the one API error mapper, tested over HTTP. No exception type, no parameter name
/// and no raw .NET sentence reaches the wire; known domain refusals keep their status and
/// their plain sentence; anything unknown becomes one generic 500.
/// </summary>
public class ApiErrorMapperTests
{
    private static async Task<(WebApplication App, HttpClient Client)> HostAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        var app = builder.Build();

        app.MapGet("/api/test/rule", (IPiiMasker masker) =>
            ApiErrors.RunAsync<object>(masker, () => throw new LedgerRuleException("That period is locked.")));
        app.MapGet("/api/test/argument", (IPiiMasker masker) =>
            ApiErrors.RunAsync<object>(masker, () => throw new ArgumentException("Miles must be greater than zero.")));
        app.MapGet("/api/test/argument-with-parameter", (IPiiMasker masker) =>
            ApiErrors.RunAsync<object>(masker, () => throw new ArgumentException("Bad value.", "miles")));
        app.MapGet("/api/test/out-of-range", (IPiiMasker masker) =>
            ApiErrors.RunAsync<object>(masker, () => throw new ArgumentOutOfRangeException("miles", "Specified argument was out of the range of valid values.")));
        app.MapGet("/api/test/unknown", (IPiiMasker masker) =>
            ApiErrors.RunAsync<object>(masker, () => throw new InvalidOperationException("sensitive-detail-boom")));
        app.MapGet("/api/test/conflict", (IPiiMasker masker) =>
            ApiErrors.RunAsync<object>(masker, () => throw new PeriodReopenConflictException()));

        await app.StartAsync();
        return (app, app.GetTestClient());
    }

    private static async Task<string> BodyAsString(HttpResponseMessage response)
        => await response.Content.ReadAsStringAsync();

    [Fact]
    public async Task Rule_and_argument_refusals_answer_400_with_the_plain_sentence_only()
    {
        var (app, client) = await HostAsync();
        await using (app)
        {
            foreach (var route in new[] { "/api/test/rule", "/api/test/argument" })
            {
                var response = await client.GetAsync(route);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var body = await BodyAsString(response);
                Assert.Contains("error", body);
                body.NoExceptionText();
            }

            var rule = await BodyAsString(await client.GetAsync("/api/test/rule"));
            Assert.Contains("That period is locked.", rule);
        }
    }

    [Fact]
    public async Task An_argument_exception_loses_its_parameter_name_on_the_wire()
    {
        var (app, client) = await HostAsync();
        await using (app)
        {
            var response = await client.GetAsync("/api/test/argument-with-parameter");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await BodyAsString(response);
            Assert.Contains("Bad value.", body);
            Assert.DoesNotContain("Parameter", body, StringComparison.Ordinal);
            Assert.DoesNotContain("miles", body, StringComparison.Ordinal);
            body.NoExceptionText();
        }
    }

    [Fact]
    public async Task An_out_of_range_exception_becomes_one_plain_sentence()
    {
        var (app, client) = await HostAsync();
        await using (app)
        {
            var response = await client.GetAsync("/api/test/out-of-range");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await BodyAsString(response);
            Assert.Contains("outside the allowed range", body);
            Assert.DoesNotContain("Specified argument", body, StringComparison.Ordinal);
            body.NoExceptionText();
        }
    }

    [Fact]
    public async Task An_unknown_exception_answers_one_generic_500_that_names_no_type_and_quotes_no_message()
    {
        var (app, client) = await HostAsync();
        await using (app)
        {
            var response = await client.GetAsync("/api/test/unknown");
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            var body = await BodyAsString(response);
            Assert.DoesNotContain("sensitive-detail-boom", body, StringComparison.Ordinal);
            Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
            body.NoExceptionText();
        }
    }

    [Fact]
    public async Task A_conflict_keeps_its_409_and_its_plain_sentence()
    {
        var (app, client) = await HostAsync();
        await using (app)
        {
            var response = await client.GetAsync("/api/test/conflict");
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = await BodyAsString(response);
            Assert.Contains("UNLOCK", body);
            body.NoExceptionText();
        }
    }
}

internal static class ApiErrorBodyAssertions
{
    /// <summary>No .NET exception type name and no parameter-name suffix anywhere in the body.</summary>
    public static void NoExceptionText(this string body)
    {
        foreach (var raw in new[]
                 {
                     "Exception", "Parameter '", "StackTrace", " at ", "System.",
                 })
        {
            Assert.DoesNotContain(raw, body, StringComparison.Ordinal);
        }
    }
}
