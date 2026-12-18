using Application.Interfaces;

namespace Application.Charts;

public sealed record BookKindView(string Kind, string Label, string Description, IReadOnlyList<int> TaxYears);

public sealed record CurrentBooksView(string Kind, string ChartName, int AccountCount, int TaxYear, string? TaxFormMap, string AccountingBasis = "cash", string BusinessName = "");

public sealed record BookSettingsView(IReadOnlyList<BookKindView> Kinds, CurrentBooksView? Current);

/// <summary>The kinds on offer, and the books that already exist (null until setup).</summary>
public sealed class GetBookSettings(
    IChartOfAccountsSeeder seeder,
    ITaxMapCatalog maps,
    IBookSettingsStore settings,
    IChartAccountCounter accounts)
{
    public async Task<BookSettingsView> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var kinds = seeder.SupportedKinds
            .Select(kind =>
            {
                var kindInfo = BookKinds.Find(kind);
                return new BookKindView(kind, kindInfo?.Label ?? kind, kindInfo?.Description ?? string.Empty, maps.YearsFor(kind));
            })
            .ToList();

        var current = await settings.GetAsync(cancellationToken);
        if (current is null)
        {
            return new BookSettingsView(kinds, null);
        }

        var seed = await seeder.LoadAsync(current.Chart, cancellationToken);
        var info = BookKinds.Find(current.Chart);
        var hasMap = maps.YearsFor(current.Chart).Contains(current.TaxYear);
        var view = new CurrentBooksView(
            current.Chart,
            seed.DisplayName,
            await accounts.CountAsync(cancellationToken),
            current.TaxYear,
            hasMap ? info?.TaxFormLabel : null,
            string.IsNullOrWhiteSpace(current.AccountingBasis) ? "cash" : current.AccountingBasis,
            current.BusinessName);
        return new BookSettingsView(kinds, view);
    }
}
