using Application.Interfaces;
using Application.Vendors;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Pii;

/// <summary>
/// Names already stored on the open books: vendors and expense payees.
/// The business name, a company name and a value that is already a mask token are not person names.
/// </summary>
public sealed class BookKnownPersonNames : IKnownPersonNames
{
    private readonly IServiceScopeFactory _scopes;
    private IReadOnlyList<string>? _cached;

    // A vendor save drops the tokens at once. The short life covers books opened or restored under them.
    private const long TokenLifeMs = 5_000;
    private volatile TokenCopy? _tokens;

    public BookKnownPersonNames(IServiceScopeFactory scopes) => _scopes = scopes;

    public IReadOnlyList<string> Current()
    {
        if (_cached is not null)
        {
            return _cached;
        }

        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;
        var business = services.GetService<IBookSettingsStore>()?.GetAsync().GetAwaiter().GetResult()?.BusinessName;
        var names = new List<string>();
        var vendors = services.GetService<IVendorStore>();
        if (vendors is not null)
        {
            foreach (var vendor in vendors.ListAsync().GetAwaiter().GetResult())
            {
                Add(names, vendor.Name, business);
            }
        }

        var expenses = services.GetService<IExpenseStore>();
        if (expenses is not null)
        {
            foreach (var expense in expenses.ListAsync().GetAwaiter().GetResult())
            {
                Add(names, expense.PaidTo, business);
            }
        }

        _cached = names;
        return names;
    }

    public IReadOnlyList<string> Tokens()
    {
        if (_tokens is { } kept && Environment.TickCount64 - kept.LoadedAt < TokenLifeMs)
        {
            return kept.Tokens;
        }

        using var scope = _scopes.CreateScope();
        var vendors = scope.ServiceProvider.GetService<IVendorStore>()?.ListAsync().GetAwaiter().GetResult() ?? [];
        var tokens = vendors.Select(vendor => vendor.Name)
            .Where(name => name.Contains(" fp:", StringComparison.Ordinal)).ToArray();
        _tokens = new TokenCopy(tokens, Environment.TickCount64);
        return tokens;
    }

    public void Refresh() => _tokens = null;

    private sealed record TokenCopy(IReadOnlyList<string> Tokens, long LoadedAt);

    // shortcut: sync-over-async because Current() is synchronous, upgrade when the port is async.
    private static void Add(List<string> names, string? value, string? business)
    {
        var name = (value ?? string.Empty).Trim();
        if (name.Length == 0 || name.Contains(" fp:", StringComparison.Ordinal) || VendorNamePrivacy.IsCompany(name))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(business) && name.Equals(business.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (names.Any(existing => existing.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        names.Add(name);
    }
}
