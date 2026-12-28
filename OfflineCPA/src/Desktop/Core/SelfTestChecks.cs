using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Backend.Security;

namespace TrueBalance.Desktop;

/// <summary>
/// A self-test check failed. The message is written by us: it names a step and a status
/// code, never a response body, a path or a secret, so it is safe to print.
/// </summary>
public sealed class SelfTestFailure(string message) : InvalidOperationException(message);

/// <summary>
/// The checks behind <c>TrueBalance.exe --self-test</c>. They take an HttpClient, so a test
/// can run them against a fake or a real in-process server. They never create one.
/// Failure messages name the step and the status code, never a body, a path or a secret.
/// </summary>
public static partial class SelfTestChecks
{
    private const string FakeStatement =
        "date,description,amount,balance\n" +
        "2026-03-02,Fake Market 1,-42.10,957.90\n" +
        "2026-03-09,Fake Market 2,-18.35,939.55\n" +
        "2026-03-15,Fake Market 3,-9.99,929.56\n";

    [GeneratedRegex("""<meta name="tb-token" content="(?<token>[^"]+)""")]
    private static partial Regex TokenMeta();

    [GeneratedRegex("""(?:src|href)="(?<path>/assets/[^"]+\.(?:js|css))""")]
    private static partial Regex AssetReference();

    /// <summary>
    /// The screens must come from inside the exe: "/" is the real index.html, and one script
    /// or style sheet it names under /assets/ loads with the right type. Returns the launch token.
    /// </summary>
    public static async Task<string> CheckScreensAsync(HttpClient http)
    {
        using var page = await http.GetAsync("/");
        if (page.StatusCode != HttpStatusCode.OK)
        {
            throw new SelfTestFailure($"The home page returned {(int)page.StatusCode}. The screens may be missing from the exe.");
        }

        foreach (var header in new[] { "Content-Security-Policy", "X-Content-Type-Options", "Referrer-Policy" })
        {
            if (!page.Headers.Contains(header))
            {
                throw new SelfTestFailure($"The page is missing the {header} header.");
            }
        }

        var html = await page.Content.ReadAsStringAsync();
        if (!html.Contains("id=\"root\"", StringComparison.Ordinal))
        {
            throw new SelfTestFailure("The home page is not the app's index.html: its root element is missing. The screens may be missing from the exe.");
        }

        var token = TokenMeta().Match(html).Groups["token"].Value;
        if (token.Length == 0)
        {
            throw new SelfTestFailure("The page does not carry the launch token.");
        }

        var asset = AssetReference().Match(html);
        if (!asset.Success)
        {
            throw new SelfTestFailure("The home page names no script or style sheet under /assets/. The screens may be missing from the exe.");
        }

        var path = asset.Groups["path"].Value;
        using var file = await http.GetAsync(path);
        if (file.StatusCode != HttpStatusCode.OK)
        {
            throw new SelfTestFailure($"A screen file under /assets/ returned {(int)file.StatusCode}. The screens may be missing from the exe.");
        }

        var expected = path.EndsWith(".css", StringComparison.Ordinal) ? "text/css" : "javascript";
        var type = file.Content.Headers.ContentType?.MediaType ?? string.Empty;
        if (!type.Contains(expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new SelfTestFailure($"A screen file under /assets/ came back as '{type}', not {expected}.");
        }

        if ((await file.Content.ReadAsByteArrayAsync()).Length == 0)
        {
            throw new SelfTestFailure("A screen file under /assets/ is empty.");
        }

        return token;
    }

    /// <summary>
    /// Setup, lock and unlock, import three fake rows, post them and export a report, all over
    /// HTTP with the launch token. <paramref name="addPeriod"/> adds the 2026 period: no route
    /// creates one yet (backlog TD-013), so the host does it. Each finished step is reported.
    /// The export must land inside <paramref name="outputFolder"/>, never in the person's Documents.
    /// </summary>
    public static async Task RunFlowAsync(HttpClient http, string token, Func<Task> addPeriod, Action<string> report, string outputFolder)
    {
        var passphrase = "synthetic self-test passphrase " + Guid.NewGuid().ToString("N");

        await Send(http, token, "setup", HttpMethod.Post, "/api/books/setup", Json(new { kind = "household" }));
        await Send(http, token, "setup", HttpMethod.Post, "/api/vault/setup", Json(new { passphrase }));
        report("setup ok");

        await Send(http, token, "lock", HttpMethod.Post, "/api/vault/lock", Json(new { }));
        using (var locked = await http.SendAsync(Request(token, HttpMethod.Get, "/api/books/settings", null)))
        {
            if (locked.StatusCode != HttpStatusCode.BadRequest)
            {
                throw new SelfTestFailure($"The locked books answered {(int)locked.StatusCode}, not the unlock error.");
            }
        }

        await Send(http, token, "unlock", HttpMethod.Post, "/api/vault/unlock", Json(new { passphrase }));
        report("unlock ok");

        await addPeriod();
        var chart = await Read(http, token, "accounts", "/api/ledger/accounts");
        var bank = AccountId(chart, "1000");
        var category = AccountId(chart, "5200");

        var upload = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(FakeStatement)), "file", "synthetic-statement.csv" },
        };
        var uploaded = await Send(http, token, "import", HttpMethod.Post, "/api/upload", upload);
        var batch = uploaded.GetProperty("importBatchId").GetGuid();
        var layout = new { amountLayout = 0 };
        var imported = await Send(http, token, "import", HttpMethod.Post, $"/api/imports/{batch}/import",
            Json(new { bankAccountId = bank, bankName = "Fake Bank 1", layout }));
        var staged = imported.GetProperty("rows").GetInt32();
        if (staged != 3)
        {
            throw new SelfTestFailure($"The import staged {staged} rows, not 3.");
        }

        report("import ok");

        var rows = await Read(http, token, "post", $"/api/imports/{batch}/rows");
        foreach (var item in rows.EnumerateArray())
        {
            var id = item.GetProperty("row").GetProperty("id").GetGuid();
            await Send(http, token, "post", HttpMethod.Post, $"/api/imports/rows/{id}/post",
                Json(new { categoryAccountId = category }));
        }

        report("post ok");

        using var export = await http.SendAsync(Request(token, HttpMethod.Get, "/api/reports/profit-and-loss?year=2026&format=csv", null));
        if (export.StatusCode != HttpStatusCode.OK)
        {
            throw new SelfTestFailure($"The export step returned {(int)export.StatusCode}.");
        }

        // BG-149: the backend writes the file itself and returns { savedTo, fileName }.
        var exportJson = await export.Content.ReadAsStringAsync();
        using var exportDoc = JsonDocument.Parse(exportJson);
        var savedTo = exportDoc.RootElement.GetProperty("savedTo").GetString();
        if (string.IsNullOrWhiteSpace(savedTo) || !File.Exists(savedTo))
        {
            throw new SelfTestFailure("The exported report file was not written to disk.");
        }

        if (!IsInside(savedTo, outputFolder))
        {
            throw new SelfTestFailure("The exported report was written outside the self-test folder.");
        }

        var exportBytes = await File.ReadAllBytesAsync(savedTo);
        if (exportBytes.Length == 0)
        {
            throw new SelfTestFailure("The exported report file is empty.");
        }

        var csv = await File.ReadAllTextAsync(savedTo, Encoding.UTF8);
        if (!csv.Contains("Groceries", StringComparison.Ordinal) || !csv.Contains("70.44", StringComparison.Ordinal))
        {
            throw new SelfTestFailure("The exported report does not show the posted rows.");
        }

        report("export ok");
    }

    private static bool IsInside(string file, string folder)
        => Path.GetFullPath(file).StartsWith(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static Guid AccountId(JsonElement chart, string code)
    {
        foreach (var account in chart.EnumerateArray())
        {
            if (account.GetProperty("code").GetString() == code)
            {
                return account.GetProperty("accountId").GetGuid();
            }
        }

        throw new SelfTestFailure($"The chart of accounts has no account {code}.");
    }

    private static JsonContent Json<T>(T value) => JsonContent.Create(value);

    private static HttpRequestMessage Request(string token, HttpMethod method, string path, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add(LocalRequestGuardMiddleware.TokenHeader, token);
        return request;
    }

    private static async Task<JsonElement> Read(HttpClient http, string token, string step, string path)
        => await Send(http, token, step, HttpMethod.Get, path, null);

    private static async Task<JsonElement> Send(
        HttpClient http, string token, string step, HttpMethod method, string path, HttpContent? content)
    {
        using var response = await http.SendAsync(Request(token, method, path, content));
        if (!response.IsSuccessStatusCode)
        {
            throw new SelfTestFailure($"The {step} step returned {(int)response.StatusCode}.");
        }

        var body = await response.Content.ReadAsStringAsync();
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }
}
