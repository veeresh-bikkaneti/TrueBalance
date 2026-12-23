using System.Text.RegularExpressions;
using Domain.Pii;

namespace Infrastructure.Pii.Detectors;

/// <summary>
/// Local name rules only. Known names match anywhere. Label text is masked
/// only after Name:, Pay to, Employee, or Bill to. No network.
/// </summary>
public sealed partial class PersonNameDetector : IPiiDetector
{
    // Name: needs the colon so "Name the file" stays. The other labels do not.
    [GeneratedRegex(@"(?:Name\s*:|(?:Pay\s+to|Bill\s+to|Employee)(?!\p{L})\s*:?)\s*")]
    private static partial Regex Label();

    private IReadOnlyList<string> _known = [];
    private string? _business;

    public PersonNameDetector(IEnumerable<string>? knownPersonNames = null, string? businessName = null)
    {
        SetKnownNames(knownPersonNames, businessName);
    }

    public PiiType Type => PiiType.PersonName;

    public void SetKnownNames(IEnumerable<string>? names, string? businessName = null)
    {
        _business = string.IsNullOrWhiteSpace(businessName) ? null : businessName.Trim();
        _known = (names ?? [])
            .Select(name => name.Trim())
            .Where(name => name.Length > 0 && !IsBusiness(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(name => name.Length)
            .ToArray();
    }

    public IEnumerable<PiiMatch> Find(string text)
    {
        var taken = new List<(int Start, int End)>();
        foreach (var name in _known)
        {
            foreach (var span in PhraseSpans(text, name))
            {
                if (Overlaps(taken, span))
                {
                    continue;
                }

                taken.Add(span);
                yield return Match(text, span);
            }
        }

        foreach (Match label in Label().Matches(text))
        {
            var span = WordsAfter(text, label.Index + label.Length, label.Value.StartsWith("Name", StringComparison.Ordinal));
            if (span.End <= span.Start || Overlaps(taken, span) || IsBusiness(text[span.Start..span.End]))
            {
                continue;
            }

            taken.Add(span);
            yield return Match(text, span);
        }
    }

    private bool IsBusiness(string value) =>
        _business is not null && value.Trim().Equals(_business, StringComparison.OrdinalIgnoreCase);

    private static PiiMatch Match(string text, (int Start, int End) span) =>
        new(PiiType.PersonName, text[span.Start..span.End], span.Start, span.End - span.Start);

    private static bool Overlaps(List<(int Start, int End)> taken, (int Start, int End) span) =>
        taken.Any(item => span.Start < item.End && span.End > item.Start);

    internal static IEnumerable<(int Start, int End)> PhraseSpans(string text, string name)
    {
        var from = 0;
        while (from <= text.Length - name.Length)
        {
            var at = text.IndexOf(name, from, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                yield break;
            }

            var end = at + name.Length;
            if ((at == 0 || !char.IsLetter(text[at - 1])) && (end == text.Length || !char.IsLetter(text[end])))
            {
                yield return (at, end);
            }

            from = at + 1;
        }
    }

    // Name: takes the next 1-3 words in any case. The other labels take a
    // capitalized run and stop at the first lowercase word.
    private static (int Start, int End) WordsAfter(string text, int index, bool anyCase)
    {
        var start = index;
        var end = index;
        var words = 0;
        while (words < 3 && index < text.Length)
        {
            while (index < text.Length && text[index] == ' ')
            {
                index++;
            }

            if (index >= text.Length || !char.IsLetter(text[index]))
            {
                break;
            }

            if (!anyCase && !char.IsUpper(text[index]))
            {
                break;
            }

            if (words == 0)
            {
                start = index;
            }

            index++;
            while (index < text.Length && (char.IsLetter(text[index]) || text[index] is '\'' or '-' or '.'))
            {
                index++;
            }

            end = index;
            words++;
            if (index < text.Length && text[index] != ' ')
            {
                break;
            }
        }

        return words == 0 ? (index, index) : (start, end);
    }
}
