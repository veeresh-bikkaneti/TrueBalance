namespace Infrastructure.Papers.Templates;

/// <summary>
/// Pre-selects a column index per field from the header words of a new layout
/// (date, posted, description, payee, amount, debit, credit, balance). A guess
/// is only a guess: the template is saved only when a person confirms it.
/// </summary>
public static class MapGuesser
{
    /// <summary>The fields a layout can pre-select, in the order they claim columns.</summary>
    public static readonly IReadOnlyList<string> Fields =
    [
        "date", "posted", "description", "payee", "amount", "debit", "credit", "balance"
    ];

    private static readonly IReadOnlyDictionary<string, string[]> Words =
        new Dictionary<string, string[]>
        {
            ["date"] = ["date"],
            ["posted"] = ["posted", "posting", "post date"],
            ["description"] = ["description", "details", "narrative", "memo"],
            ["payee"] = ["payee", "payer"],
            ["amount"] = ["amount", "amt"],
            ["debit"] = ["debit", "withdrawal", "money out", "charge"],
            ["credit"] = ["credit", "deposit", "money in"],
            ["balance"] = ["balance"]
        };

    /// <summary>Returns each field name mapped to a column index, or null when no header matches.</summary>
    public static IReadOnlyDictionary<string, int?> Guess(IReadOnlyList<string> headers)
    {
        var normalized = headers.Select(h => h.Trim().ToLowerInvariant()).ToList();
        var taken = new HashSet<int>();
        var guess = new Dictionary<string, int?>(StringComparer.Ordinal);

        foreach (var field in Fields)
        {
            int? index = null;
            for (var i = 0; i < normalized.Count; i++)
            {
                if (taken.Contains(i))
                {
                    continue;
                }

                if (Words[field].Any(word => normalized[i].Contains(word, StringComparison.Ordinal)))
                {
                    index = i;
                    taken.Add(i);
                    break;
                }
            }

            guess[field] = index;
        }

        return guess;
    }
}
