namespace TrueBalance.Desktop;

/// <summary>What the window does with a navigation.</summary>
public enum NavigationDecision
{
    Allow,
    Cancel,
}

/// <summary>
/// Decides whether the window may follow a navigation. Pure: it only looks at the
/// URL and the port the local server was given. Everything that is not the app's
/// own origin is cancelled.
/// </summary>
public sealed class NavigationGuard
{
    private readonly int _port;

    public NavigationGuard(int port)
    {
        _port = port;
    }

    public NavigationDecision Decide(Uri? target)
    {
        if (target is null || !target.IsAbsoluteUri)
        {
            return NavigationDecision.Cancel;
        }

        // The view's own blank page, used while it initialises.
        if (string.Equals(target.Scheme, "about", StringComparison.OrdinalIgnoreCase)
            && string.Equals(target.AbsolutePath, "blank", StringComparison.OrdinalIgnoreCase))
        {
            return NavigationDecision.Allow;
        }

        if (!string.Equals(target.Scheme, "http", StringComparison.OrdinalIgnoreCase))
        {
            return NavigationDecision.Cancel; // covers file:, data:, javascript:, https: and anything else
        }

        if (!string.Equals(target.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase))
        {
            return NavigationDecision.Cancel; // another host, including "localhost"
        }

        if (target.Port != _port)
        {
            return NavigationDecision.Cancel; // another server on this PC
        }

        return NavigationDecision.Allow;
    }
}
