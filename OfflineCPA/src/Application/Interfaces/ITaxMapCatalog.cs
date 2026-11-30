using Application.Charts;

namespace Application.Interfaces;

public interface ITaxMapCatalog
{
    TaxMap Find(string chart, int taxYear);

    int LatestYear(string chart);

    /// <summary>Every tax year this chart has a map for, oldest first. Empty when the chart has none.</summary>
    IReadOnlyList<int> YearsFor(string chart);

    /// <summary>Smallest payment that calls for a 1099 in the given tax year.</summary>
    decimal Form1099Threshold(int taxYear);
}
