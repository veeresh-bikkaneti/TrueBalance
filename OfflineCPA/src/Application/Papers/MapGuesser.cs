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
        ("vehicle", new[] { "vehicle", "car" }),
        ("category", new[] { "category" }),
        ("receipt", new[] { "receipt" })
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
                index = normalized.FindIndex(h => h.Contains(word));
                if (index >= 0) break;
            }
            map[field.Name] = index >= 0 ? new FieldMapEntry(index) : null;
        }
        return map;
    }
}
