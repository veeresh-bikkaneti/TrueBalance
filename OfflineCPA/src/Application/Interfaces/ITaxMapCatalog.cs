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

    /// <summary>The year's 1099 limit and the source link from its data file. False when the year has no data file.</summary>
    bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl);

    /// <summary>The year's business mileage rates by date window. Empty when the year has none on file.</summary>
    IReadOnlyList<MileageRate> MileageRates(int taxYear) => [];
}

public sealed record MileageRate(DateOnly From, DateOnly To, decimal Rate);
