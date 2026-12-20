using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-186 (decision 11) through the real HTTP host from fresh seeded books: the check screen runs
/// every check Add runs, through the same validator, and answers Add's own sentence. A statement
/// whose rows all read fine but that Add would refuse is therefore never shown Ready.
/// </summary>
public sealed class AddChecksAtReviewRouteTests : IDisposable
{
    private const string StatementCsv = """
        Date,Description,Amount,Balance
        01/02/2026,Coffee shop,-4.50,995.50
        01/05/2026,Client payment,200.00,1195.50
        01/10/2026,Office supplies,-500.00,695.50
        """;

    private const string NoBankAccount = "Pick the bank account these lines belong to.";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-add-checks", Guid.NewGuid().ToString("N"));

    public AddChecksAtReviewRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Review_names_the_sentence_Add_would_give_so_the_paper_never_shows_Ready()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = (await host.GetAsync("/api/ledger/accounts"))
            .EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        var paper = await host.UploadAsync(StatementCsv, "january.csv");
        // The file reads fine: kind and layout are saved and every row became a record.
        await host.SaveStatementTemplateAsync(paper);
        var review = await host.GetAsync($"/api/papers/{paper}/review");
        Assert.Equal(3, review.GetProperty("records").GetArrayLength());
        Assert.NotEmpty(review.GetProperty("checks").EnumerateArray());

        // Add would refuse this paper, so the check screen says what Add would say, word for word.
        Assert.Equal(NoBankAccount, Refusal(review));
        var refusedAdd = await host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = (Guid?)null });
        Assert.Equal(HttpStatusCode.BadRequest, refusedAdd.StatusCode);
        Assert.Equal(NoBankAccount, await ErrorSentenceAsync(refusedAdd));
        Assert.Empty((await host.GetAsync("/api/imports")).EnumerateArray());

        // With the account picked the same paper is Ready: no sentence, and Add goes through.
        Ready(await host.GetAsync($"/api/papers/{paper}/review?bankAccountId={bank}"));
        var added = await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });
        Assert.Equal("import", added.GetProperty("destination").GetString());

        // Once it is added, the review refuses a second Add with Add's own sentence too.
        Assert.Equal("This paper was already added. Nothing was saved twice.",
            Refusal(await host.GetAsync($"/api/papers/{paper}/review?bankAccountId={bank}")));
    }

    /// <summary>The sentence the review would refuse Add with, or null when Add would go ahead.</summary>
    private static string? Refusal(JsonElement review) =>
        review.TryGetProperty("refusal", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static void Ready(JsonElement review) =>
        Assert.True(Refusal(review) is null, $"expected no refusal, got \"{Refusal(review)}\"");

    private static async Task<string> ErrorSentenceAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await TestHost.BodyAsync(response));
        return body.RootElement.GetProperty("error").GetString() ?? string.Empty;
    }
}
