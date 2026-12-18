using System.Text.RegularExpressions;
using Backend.Security;

namespace TrueBalance.Tests.Security;

/// <summary>
/// W1 item 3: the strict CSP allows fonts only from this app's own server
/// (<c>font-src 'self'</c>), so a font inlined as a base64 data URL is blocked and the
/// paper inbox drew blank dashes. The fix is to ship every font as a file, never to widen
/// the CSP. This reads the built screens and the policy that governs them.
/// </summary>
public sealed class CspFontTests
{
    /// <summary>
    /// The screens build writes these folders. A machine or job that never built the
    /// screens has no artefact to read, and the fact says so instead of passing quietly.
    /// </summary>
    private static string? BuiltScreensFolder()
    {
        var root = RepoRoot();
        foreach (var relative in new[] { Path.Combine("OfflineCPA", "frontend", "dist") })
        {
            var candidate = Path.Combine(root, relative);
            if (Directory.Exists(Path.Combine(candidate, "assets")))
            {
                return candidate;
            }
        }

        return null;
    }

    [Fact]
    public void The_policy_still_allows_fonts_only_from_this_server()
    {
        // The cause was the inlined font, not a policy that was too tight: widening
        // font-src to data: would let any stylesheet pull a font out of a data URL.
        var policy = SecurityHeadersMiddleware.ContentSecurityPolicy;
        Assert.Contains("font-src 'self'", policy);
        Assert.DoesNotContain("font-src 'self' data:", policy);
        Assert.DoesNotContain("data:", policy.Replace("img-src 'self' data:", string.Empty));
    }

    [BuiltScreensFact]
    public void The_built_styles_ship_every_font_as_a_file_the_server_can_serve()
    {
        var folder = BuiltScreensFolder()!;
        var files = Directory.GetFiles(Path.Combine(folder!, "assets"), "*.css", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(folder!, "*.css", SearchOption.TopDirectoryOnly))
            .ToList();
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("data:font", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("data:application/font", text, StringComparison.OrdinalIgnoreCase);
            foreach (var url in FontUrls(text))
            {
                Assert.False(url.StartsWith("data:", StringComparison.OrdinalIgnoreCase), $"{Path.GetFileName(file)} inlines a font: {url[..40]}");
                Assert.False(Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile,
                    $"{Path.GetFileName(file)} loads a font from {url}, which the strict CSP blocks");
                var target = Path.Combine(folder!, url.TrimStart('/', '.').Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(target), $"{Path.GetFileName(file)} points at {url}, which is not in the build");
            }
        }
    }

    /// <summary>The src urls of every @font-face rule, quoted or not.</summary>
    private static IEnumerable<string> FontUrls(string css)
    {
        foreach (Match face in Regex.Matches(css, @"@font-face\s*\{(?<body>[^}]*)\}", RegexOptions.IgnoreCase))
        {
            foreach (Match url in Regex.Matches(face.Groups["body"].Value, @"url\(\s*['""]?(?<url>[^'"")\s]+)['""]?\s*\)"))
            {
                yield return url.Groups["url"].Value;
            }
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OfflineCPA", "src")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Repo root not found above the test output.");
    }
}
