using Application.Charts;

namespace Application.Interfaces;

public interface IChartOfAccountsSeeder
{
    IReadOnlyList<string> SupportedKinds { get; }

    Task<ChartSeedFile> LoadAsync(string kind, CancellationToken cancellationToken = default);

    /// <summary>Seeds the chart. A year must have a map; with none given, the latest year is used.</summary>
    Task<int> SeedAsync(string kind, int? taxYear = null, CancellationToken cancellationToken = default);
}
