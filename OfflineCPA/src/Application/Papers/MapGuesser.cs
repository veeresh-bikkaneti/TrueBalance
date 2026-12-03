using Application.Papers.Ports;

namespace Application.Papers;

/// <summary>
/// Guesses a field-to-column map from header words (date, posted, description, payee,
/// amount, debit, credit, balance, and the fields later kinds add). A guess is only a
/// guess: the template is saved only when a person presses "Save template and read".
/// </summary>
public static class MapGuesser
{
    private static readonly (string Field, string[] Words)[] Rules =
    {
        ("date", new[] { "date", "posted" }),
        ("description", new[] { "description", "payee", "details", "memo", "narrative" }),
        ("paidTo", new[] { "paid to", "payee", "vendor", "paid" }),
        ("amount", new[] { "amount", "amt", "total" }),
        ("debit", new[] { "debit", "withdrawal", "money out", "charge" }),
        ("credit", new[] { "credit", "deposit", "money in", "payment" }),
        ("balance", new[] { "balance" }),
        ("destination", new[] { "destination", "to", "where" }),
        ("purpose", new[] { "purpose", "business purpose", "reason" }),
        ("miles", new[] { "miles", "mileage" }),
        ("odometerStart", new[] { "odometer start", "start", "starting odometer", "from odometer" }),
        ("odometerEnd", new[] { "odometer end", "end", "ending odometer", "to odometer" }),
        ("startingPoint", new[] { "starting point", "from", "origin" }),
        ("vehicle", new[] { "vehicle", "car" }),
        ("personal", new[] { "personal", "personal flag" }),
        ("category", new[] { "category" }),
        ("receipt", new[] { "receipt", "receipt kept" }),
        ("paidWith", new[] { "paid with", "payment method", "method" }),
        ("paymentMethod", new[] { "payment method", "paid with", "method", "payment" })
    };

    public static IReadOnlyDictionary<string, FieldMapEntry?> Guess(IReadOnlyList<PaperField> fields, IReadOnlyList<string> headers)
    {
        var map = new Dictionary<string, FieldMapEntry?>();
        var normalized = headers.Select(h => h.Trim().ToLowerInvariant()).ToList();
        foreach (var field in fields)
        {
            var rule = Rules.FirstOrDefault(r => r.Field == field.Name);
            if (rule.Words is null) { map[field.Name] = null; continue; }
            var index = -1;
            foreach (var word in rule.Words)
            {
                index = normalized.FindIndex(h => ContainsPhrase(h, word));
                if (index >= 0) break;
            }
            map[field.Name] = index >= 0 ? new FieldMapEntry(index) : null;
        }
        return map;
    }

    // Spaces and punctuation split a header into words, so "Total" never matches the word "to".
    private static readonly char[] Separators =
        Enumerable.Range(0, 128).Select(c => (char)c)
            .Where(c => char.IsWhiteSpace(c) || char.IsPunctuation(c))
            .Concat(new[] { '–', '—', '‘', '’', '“', '”' })
            .ToArray();

    /// <summary>Whole-word match: the phrase must appear as consecutive whole words of the header.</summary>
    private static bool ContainsPhrase(string normalizedHeader, string phrase)
    {
        var tokens = normalizedHeader.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var words = phrase.Split(' ');
        for (var i = 0; i + words.Length <= tokens.Length; i++)
        {
            var match = true;
            for (var j = 0; j < words.Length; j++)
            {
                if (!string.Equals(tokens[i + j], words[j], StringComparison.Ordinal))
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return true;
            }
        }

        return false;
    }
}
