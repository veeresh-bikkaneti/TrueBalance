using System.Text.Json;
using Application.Charts;
using Application.Interfaces;

namespace Infrastructure.TaxMaps;

/// <summary>
/// Reads tax maps from a folder: one map per *.json file, and yearly figures in years/{year}.json.
/// A new year is a new file, with no code change.
/// </summary>
public sealed class JsonTaxMapCatalog(string directory) : ITaxMapCatalog
{
    public TaxMap Find(string chart, int taxYear) =>
        Load().SingleOrDefault(m => m.Chart == chart && m.TaxYear == taxYear)
        ?? throw new InvalidOperationException($"No tax map for chart '{chart}' and tax year {taxYear}.");

    public int LatestYear(string chart) =>
        Load().Where(m => m.Chart == chart).Select(m => (int?)m.TaxYear).Max()
        ?? throw new InvalidOperationException($"No tax map for chart '{chart}'.");

    public IReadOnlyList<int> YearsFor(string chart) =>
        Load().Where(m => m.Chart == chart).Select(m => m.TaxYear).OrderBy(y => y).ToList();

    public decimal Form1099Threshold(int taxYear) =>
        TryGetForm1099Threshold(taxYear, out var threshold, out _)
            ? threshold
            : throw new InvalidOperationException($"No yearly tax figures for {taxYear}.");

    public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
    {
        threshold = 0m;
        sourceUrl = null;
        var path = Path.Combine(directory, "years", $"{taxYear}.json");
        if (!File.Exists(path))
        {
            return false;
        }

        using var year = JsonDocument.Parse(File.ReadAllText(path));
        threshold = year.RootElement.GetProperty("form1099Threshold").GetDecimal();
        if (year.RootElement.TryGetProperty("sources", out var sources) && sources.ValueKind == JsonValueKind.Array)
        {
            sourceUrl = sources.EnumerateArray().FirstOrDefault().ValueKind == JsonValueKind.String
                ? sources[0].GetString()
                : null;
        }

        return true;
    }

    public IReadOnlyList<MileageRate> MileageRates(int taxYear)
    {
        var path = Path.Combine(directory, "years", $"{taxYear}.json");
        if (!File.Exists(path))
        {
            return [];
        }

        using var year = JsonDocument.Parse(File.ReadAllText(path));
        return year.RootElement.TryGetProperty("mileageRates", out var rates)
            ? rates.EnumerateArray().Select(r => new MileageRate(
                DateOnly.Parse(r.GetProperty("from").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                DateOnly.Parse(r.GetProperty("to").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                r.GetProperty("rate").GetDecimal())).ToList()
            : [];
    }

    private IEnumerable<TaxMap> Load()
    {
        foreach (var file in Directory.GetFiles(directory, "*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var root = document.RootElement;
            var errors = TaxMapValidator.Validate(root);
            if (errors.Count > 0)
            {
                throw new InvalidOperationException($"Tax map '{Path.GetFileName(file)}' is broken: {string.Join(" ", errors)}");
            }

            yield return new TaxMap(
                root.GetProperty("chart").GetString()!,
                root.GetProperty("taxYear").GetInt32(),
                root.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("id").GetString()!).ToList(),
                root.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("id").GetString()!).ToHashSet(),
                root.GetProperty("accounts").EnumerateObject().ToDictionary(a => a.Name, a => a.Value.GetString()!),
                root.GetProperty("lines").EnumerateArray()
                    .ToDictionary(l => l.GetProperty("id").GetString()!, l => l.GetProperty("label").GetString()!));
        }
    }
}
