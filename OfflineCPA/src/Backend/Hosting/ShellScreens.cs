using Backend.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace Backend.Hosting;

/// <summary>
/// Serves the built screens when they exist (wwwroot, copied from the
/// frontend build at publish): "/" and every shell route return the page with
/// the launch token injected and no-store, hashed assets are served as static
/// files behind the same security headers, and anything else outside /api is
/// a 404. There is no directory listing. When no built wwwroot exists
/// (development), nothing is served and behaviour is unchanged.
/// </summary>
public static class ShellScreens
{
    /// <summary>The paths the shell routes to, from frontend/src/features/*/route.tsx.</summary>
    public static readonly IReadOnlyList<string> Routes = new[]
    {
        "/", "/setup", "/imports", "/intake", "/privacy", "/vault", "/vendors",
    };

    public static IApplicationBuilder UseShellScreens(this IApplicationBuilder app)
    {
        var environment = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>();
        var indexFile = Path.Combine(environment.WebRootPath ?? "", "index.html");
        if (!File.Exists(indexFile))
        {
            return app;
        }

        // Hashed assets only; the middleware never lists directories.
        app.UseStaticFiles();
        return app.UseMiddleware<ShellScreensMiddleware>();
    }

    private sealed class ShellScreensMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly string _indexFile;
        private readonly LaunchToken _token;

        public ShellScreensMiddleware(RequestDelegate next, LaunchToken token, IWebHostEnvironment environment)
        {
            _next = next;
            _token = token;
            _indexFile = Path.Combine(environment.WebRootPath ?? "", "index.html");
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var request = context.Request;
            var isScreenRequest = (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                && Routes.Contains(request.Path.Value!, StringComparer.OrdinalIgnoreCase);
            if (isScreenRequest && File.Exists(_indexFile))
            {
                context.Response.Headers.CacheControl = "no-store";
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync(LaunchPage.InjectToken(await File.ReadAllTextAsync(_indexFile), _token.Value));
                return;
            }

            await _next(context);
        }
    }
}
