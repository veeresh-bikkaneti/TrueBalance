namespace Application.Charts;

/// <summary>
/// One chart's lines for one tax year. LineOrder is the order of the "lines" array in the map
/// JSON, so a report can walk the form top to bottom. AccountLines is keyed by four-digit account
/// code; LineLabels maps a line id to its form label.
/// </summary>
public sealed record TaxMap(
    string Chart,
    int TaxYear,
    IReadOnlyList<string> LineOrder,
    IReadOnlySet<string> LineIds,
    IReadOnlyDictionary<string, string> AccountLines,
    IReadOnlyDictionary<string, string> LineLabels);
