namespace Application.Papers.Headers;

/// <summary>
/// The one list of header words. BG-217: the guesser, the kind's scorer and the header detector
/// all read this table, so "Withdrawals" can never match for one of them and not the others.
/// The words are data: a new paper layout adds a word here, never a branch somewhere else.
/// Case, punctuation and a trailing plural "s" are folded on both sides by <see cref="Tokens"/>,
/// so the stored words stay singular and one entry covers "charge" and "Charges".
/// </summary>
public static class HeaderVocabulary
{
    /// <summary>
    /// The words the guesser matches a column on. Kept word for word in step with the guesser's
    /// old list, so no paper that guessed a column before guesses differently now.
    /// </summary>
    private static readonly (string Field, string[] Words)[] GuessTable =
    {
        ("date", new[] { "date", "posted" }),
        ("description", new[] { "description", "payee", "details", "memo", "narrative" }),
        ("paidTo", new[] { "paid to", "payee", "vendor", "paid" }),
        ("amount", new[] { "amount", "amt", "value", "total" }),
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
        ("personal", new[] { "personal", "personal flag", "trip type" }),
        ("category", new[] { "category" }),
        ("receipt", new[] { "receipt", "receipt kept" }),
        ("paidWith", new[] { "paid with", "payment method", "method" }),
        ("paymentMethod", new[] { "payment method", "paid with", "method", "payment" })
    };

    /// <summary>Words that only help recognise a header row, never pick a column.</summary>
    private static readonly (string Field, string[] Words)[] DetectionOnlyTable =
    {
        ("date", new[] { "post date", "transaction date", "trans date", "posting date" }),
        ("balance", new[] { "running balance" })
    };

    /// <summary>Words in the lines around the table that say what the paper is (the kind's evidence).</summary>
    private static readonly (string KindId, string[] Words)[] KindLineTable =
    {
        ("statement", new[] { "statement period", "opening balance", "closing balance", "account summary" })
    };

    /// <summary>The words the guesser matches this field on, as stored (singular).</summary>
    public static IReadOnlyList<string> GuessWords(string field)
        => GuessTable.FirstOrDefault(r => r.Field == field).Words ?? Array.Empty<string>();

    /// <summary>True when a header label names this field, by any word either list holds for it.</summary>
    public static bool MatchesField(string label, string field)
        => WordsFor(field).Any(word => Matches(label, word));

    /// <summary>Whole words, folded for case, punctuation and a plural "s" on either side.</summary>
    public static bool Matches(string label, string phrase)
        => !string.IsNullOrWhiteSpace(label) && Contains(Tokens(label), Tokens(phrase));

    /// <summary>True when the label names any field at all: the detector's evidence that a row is a header.</summary>
    public static bool IsKnownLabel(string label)
        => GuessTable.Any(rule => MatchesField(label, rule.Field))
           || DetectionOnlyTable.Any(rule => MatchesField(label, rule.Field));

    /// <summary>True when a line above or below the table says what the paper is.</summary>
    public static bool MatchesKindLine(string text, string kindId)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var tokens = Tokens(text);
        return KindLineTable.Where(r => r.KindId == kindId)
            .SelectMany(r => r.Words)
            .Any(word => Contains(tokens, Tokens(word)));
    }

    /// <summary>A header label holds letters and a handful of words, never a bare value.</summary>
    public static bool LooksLikeLabel(string cell)
    {
        if (string.IsNullOrWhiteSpace(cell)) return false;
        var tokens = Tokens(cell);
        return tokens.Length is > 0 and <= 4 && tokens.Any(t => t.Any(char.IsLetter));
    }

    /// <summary>Lower case, split on spaces and punctuation, one trailing plural "s" folded away.</summary>
    public static string[] Tokens(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        return text.ToLowerInvariant()
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(Singular)
            .ToArray();
    }

    private static readonly char[] Separators =
        Enumerable.Range(0, 128).Select(c => (char)c)
            .Where(c => char.IsWhiteSpace(c) || char.IsPunctuation(c))
            .Concat(new[] { '–', '—', '‘', '’', '“', '”' })
            .ToArray();

    /// <summary>"charges" reads as "charge", "entries" as "entry", and "less" as "less".</summary>
    private static string Singular(string token)
    {
        if (token.Length < 4) return token;
        if (token.EndsWith("ies", StringComparison.Ordinal)) return token[..^3] + "y";
        if (token.EndsWith("ss", StringComparison.Ordinal)) return token;
        return token.EndsWith('s') ? token[..^1] : token;
    }

    /// <summary>Whole words, in order: "Total" never matches the word "to".</summary>
    private static bool Contains(string[] tokens, string[] phrase)
    {
        if (phrase.Length == 0) return false;
        for (var i = 0; i + phrase.Length <= tokens.Length; i++)
        {
            var match = true;
            for (var j = 0; j < phrase.Length; j++)
            {
                if (!string.Equals(tokens[i + j], phrase[j], StringComparison.Ordinal))
                {
                    match = false;
                    break;
                }
            }

            if (match) return true;
        }

        return false;
    }

    private static IReadOnlyList<string> WordsFor(string field)
        => GuessTable.Where(r => r.Field == field).SelectMany(r => r.Words)
            .Concat(DetectionOnlyTable.Where(r => r.Field == field).SelectMany(r => r.Words))
            .ToList();
}
