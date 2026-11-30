using System.Net;

namespace Backend.Security;

/// <summary>Writes the launch token into the page, so the screens can send it back on every call.</summary>
public static class LaunchPage
{
    public static string InjectToken(string html, string token)
    {
        const string head = "<head>";
        var index = html.IndexOf(head, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            throw new InvalidOperationException("The page has no <head> to carry the launch token.");
        }

        var meta = $"<meta name=\"tb-token\" content=\"{WebUtility.HtmlEncode(token)}\" />";
        return html.Insert(index + head.Length, meta);
    }
}
