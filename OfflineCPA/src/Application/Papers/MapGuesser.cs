using Application.Papers.Headers;
using Application.Papers.Ports;

namespace Application.Papers;

/// <summary>
/// Guesses a field-to-column map from header words (date, posted, description, payee,
/// amount, debit, credit, balance, and the fields later kinds add). A guess is only a
/// guess: the template is saved only when a person presses "Save template and read".
/// BG-217: the words live in <see cref="HeaderVocabulary"/>, the same list the header
/// detector and the kind's scorer read, so a plural header is guessed here too.
/// </summary>
public static class MapGuesser
{
    public static IReadOnlyDictionary<string, FieldMapEntry?> Guess(IReadOnlyList<PaperField> fields, IReadOnlyList<string> headers)
    {
        var map = new Dictionary<string, FieldMapEntry?>();
        var trimmed = headers.Select(h => h.Trim()).ToList();
        foreach (var field in fields)
        {
            var words = HeaderVocabulary.GuessWords(field.Name);
            if (words.Count == 0) { map[field.Name] = null; continue; }
            var index = -1;
            foreach (var word in words)
            {
                // "Value Date" is a day, not a sum: the amount never takes a date heading.
                index = trimmed.FindIndex(h => HeaderVocabulary.Matches(h, word)
                    && !(field.Name == "amount" && HeaderVocabulary.Matches(h, "date")));
                if (index >= 0) break;
            }
            map[field.Name] = index >= 0 ? new FieldMapEntry(index) : null;
        }
        return map;
    }
}
