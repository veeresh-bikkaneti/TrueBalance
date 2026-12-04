using Application.Backups;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace Backend.Security;

/// <summary>
/// Lets only TrueBalance's own screens talk to the local server. It refuses:
/// a Host header that is not 127.0.0.1:port (DNS rebinding), a write whose Origin is another site
/// (cross-site request forgery), and an /api request without the launch token.
/// It logs nothing: a refused request is answered and forgotten.
/// </summary>
public sealed class LocalRequestGuardMiddleware
{
    public const string TokenHeader = "X-TrueBalance-Token";

    private static readonly HashSet<string> WriteMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "POST", "PUT", "PATCH", "DELETE",
    };

    private readonly RequestDelegate _next;
    private readonly LocalServerOptions _options;
    private readonly LaunchToken _token;
    private readonly RestoreGate _restoreGate;
    private readonly bool _isDevelopment;

    public LocalRequestGuardMiddleware(
        RequestDelegate next,
        LocalServerOptions options,
        LaunchToken token,
        IHostEnvironment environment,
        RestoreGate? restoreGate = null)
    {
        _next = next;
        _options = options;
        _token = token;
        _restoreGate = restoreGate ?? new RestoreGate();
        _isDevelopment = environment.IsDevelopment();
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var devOrigin = DevOrigin();

        // While a restore swap runs, new API work is refused with a plain message.
        if (_restoreGate.Active && request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { error = BackupMessages.Restoring });
            return;
        }

        if (!HostIsAllowed(request.Host.Value, devOrigin))
        {
            context.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
            await context.Response.WriteAsJsonAsync(new { error = "This address is not TrueBalance's own." });
            return;
        }

        var origin = request.Headers.Origin.ToString();
        if (WriteMethods.Contains(request.Method) && origin.Length > 0 && !OriginIsAllowed(origin, devOrigin))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "Requests from other sites are refused." });
            return;
        }

        if (request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            && !_token.Matches(request.Headers[TokenHeader].ToString())
            && !IsDevServerRequest(request, devOrigin))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Open TrueBalance from its own window and try again." });
            return;
        }

        await _next(context);
    }

    private bool HostIsAllowed(string? host, Uri? devOrigin)
    {
        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        if (string.Equals(host, LoopbackAuthority(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return devOrigin is not null && string.Equals(host, devOrigin.Authority, StringComparison.OrdinalIgnoreCase);
    }

    private bool OriginIsAllowed(string origin, Uri? devOrigin)
    {
        if (string.Equals(origin, $"http://{LoopbackAuthority()}", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return devOrigin is not null && string.Equals(origin.TrimEnd('/'), DevOriginText(devOrigin), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>In Development only, a request from the Vite dev server may skip the token, since its page has none.</summary>
    private static bool IsDevServerRequest(HttpRequest request, Uri? devOrigin)
    {
        if (devOrigin is null)
        {
            return false;
        }

        var text = DevOriginText(devOrigin);
        var origin = request.Headers.Origin.ToString().TrimEnd('/');
        var referer = request.Headers.Referer.ToString();
        return string.Equals(origin, text, StringComparison.OrdinalIgnoreCase)
            || referer.StartsWith(text + "/", StringComparison.OrdinalIgnoreCase);
    }

    private string LoopbackAuthority() => $"127.0.0.1:{_options.Port}";

    private Uri? DevOrigin()
    {
        if (!_isDevelopment || string.IsNullOrWhiteSpace(_options.DevServerOrigin))
        {
            return null;
        }

        return Uri.TryCreate(_options.DevServerOrigin.Trim(), UriKind.Absolute, out var uri) ? uri : null;
    }

    private static string DevOriginText(Uri devOrigin) => $"{devOrigin.Scheme}://{devOrigin.Authority}";
}
