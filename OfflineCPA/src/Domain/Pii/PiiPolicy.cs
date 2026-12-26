using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Domain.Pii;

/// <summary>
/// The masking policy from ADR 0010: before statement text is stored,
/// logged, or echoed in an error, every detected value is replaced by a
/// non-destructive token holding the last four digits and a keyed
/// fingerprint, so matching still works and the full value never persists.
/// The fingerprint prefix embedded in the token is enough for row-to-row
/// matching; <see cref="MaskedValue.Fingerprint"/> carries the full digest.
/// </summary>
public sealed class PiiPolicy
{
    private const int FingerprintTokenLength = 16;
    private const int LongestSingleValue = 17;
    private const int LongestComparedName = 12;

    private static readonly Regex UuidPattern = new(
        @"(?<![0-9a-fA-F])[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}(?![0-9a-fA-F])",
        RegexOptions.Compiled);

    // Lower priority number wins an overlapping span. Routing numbers have
    // a check digit, so they outrank a plain nine-digit read; cards pass a
    // Luhn check, so they come next. Bank account patterns are the most
    // greedy, so they go last. An email goes first, because digits inside it
    // would otherwise be claimed alone and leave the rest readable. Phone
    // shapes rank just above account numbers.
    private static readonly IReadOnlyDictionary<PiiType, int> Priority = new Dictionary<PiiType, int>
    {
        [PiiType.Email] = 0,
        [PiiType.AbaRoutingNumber] = 1,
        [PiiType.Card] = 2,
        [PiiType.Ssn] = 3,
        [PiiType.EinItin] = 4,
        [PiiType.DateOfBirth] = 5,
        [PiiType.StreetAddress] = 5,
        [PiiType.Phone] = 6,
        [PiiType.BankAccountNumber] = 7,
        [PiiType.PersonName] = 8,
    };

    private static readonly IReadOnlyDictionary<PiiType, string> TypeToken = new Dictionary<PiiType, string>
    {
        [PiiType.Ssn] = "SSN",
        [PiiType.EinItin] = "EIN",
        [PiiType.AbaRoutingNumber] = "ABA",
        [PiiType.BankAccountNumber] = "ACCT",
        [PiiType.Card] = "CARD",
        [PiiType.DateOfBirth] = "DOB",
        [PiiType.StreetAddress] = "ADDR",
        [PiiType.Phone] = "PHONE",
        [PiiType.Email] = "EMAIL",
        [PiiType.PersonName] = "NAME",
    };

    // A token already written by this policy. A second pass must leave it alone.
    private static readonly Regex ExistingToken = new(
        @"\[[A-Z]+(?:\s\*{4}\d{1,4})?\sfp:[0-9a-f]+\]",
        RegexOptions.Compiled);

    private static readonly Regex NameToken = new(@"\[NAME fp:([0-9a-f]+)\]", RegexOptions.Compiled);

    // One word of a name, the same shape the name-field rule reads.
    private static readonly Regex NameWord = new(@"\p{L}[\p{L}'\-.]*", RegexOptions.Compiled);

    private const string UnknownTypeToken = "PII";

    private readonly byte[] _key;
    private readonly IReadOnlyList<IPiiDetector> _detectors;
    private IReadOnlyList<string> _knownNames = [];
    private string? _businessName;

    public PiiPolicy(byte[] key, IReadOnlyList<IPiiDetector> detectors)
    {
        _key = (byte[])key.Clone();
        _detectors = detectors;
    }

    /// <summary>Names masked on every pass. The business name is not one of them.</summary>
    public void SetKnownNames(IEnumerable<string>? names, string? businessName = null)
    {
        _businessName = string.IsNullOrWhiteSpace(businessName) ? null : businessName.Trim();
        _knownNames = (names ?? [])
            .Select(name => name.Trim())
            .Where(name => name.Length > 0 && !IsBusiness(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(name => name.Length)
            .ToArray();
    }

    /// <summary>
    /// Masks one text. <paramref name="knownTokens"/> are stored name tokens: typed words whose
    /// fingerprint matches one are masked again.
    /// </summary>
    public PiiMaskingResult Mask(string text, bool nameField = false, IReadOnlyList<string>? knownTokens = null)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Type priority first, then position: a check-digit routing number or
        // a formatted SSN that starts later must still outrank a greedy
        // account run that swallows it. Within one type, the earliest match
        // claims its span.
        // Detectors read an ASCII-digit copy of the same length, so their
        // spans index straight into the original text. Spans already masked
        // are blanked first so a fingerprint cannot be read as a new value.
        var tokenSpans = ExistingToken.Matches(text)
            .Select(m => (Start: m.Index, End: m.Index + m.Length))
            .ToList();
        var ascii = ToAsciiDigits(text);
        if (tokenSpans.Count > 0)
        {
            var blanked = ascii.ToCharArray();
            foreach (var span in tokenSpans)
            {
                for (var i = span.Start; i < span.End && i < blanked.Length; i++)
                {
                    blanked[i] = ' ';
                }
            }

            ascii = new string(blanked);
        }

        var uuidSpans = UuidPattern.Matches(text)
            .Select(m => (Start: m.Index, End: m.Index + m.Length))
            .ToList();
        var candidates = _detectors
            .SelectMany((detector, index) => detector.Find(ascii).Select(match => (DetectorIndex: index, Match: match)))
            .Where(c => !uuidSpans.Any(u => c.Match.Start < u.End && c.Match.Start + c.Match.Length > u.Start))
            .Where(c => !tokenSpans.Any(t => c.Match.Start < t.End && c.Match.Start + c.Match.Length > t.Start))
            .ToList();

        foreach (var name in _knownNames)
        {
            foreach (var span in PhraseSpans(text, name))
            {
                if (tokenSpans.Any(t => span.Start < t.End && span.End > t.Start))
                {
                    continue;
                }

                candidates.Add((int.MaxValue, new PiiMatch(PiiType.PersonName, text[span.Start..span.End], span.Start, span.End - span.Start)));
            }
        }

        foreach (var span in FingerprintSpans(text, knownTokens ?? []))
        {
            if (!tokenSpans.Any(t => span.Start < t.End && span.End > t.Start))
            {
                candidates.Add((int.MaxValue, new PiiMatch(PiiType.PersonName, text[span.Start..span.End], span.Start, span.End - span.Start)));
            }
        }

        if (nameField)
        {
            AddMarkedName(text, tokenSpans, candidates);
        }

        candidates = candidates
            .OrderBy(c => Priority.GetValueOrDefault(c.Match.Type, int.MaxValue))
            .ThenBy(c => c.Match.Start)
            .ThenByDescending(c => c.Match.Length)
            .ThenBy(c => c.DetectorIndex)
            .ToList();

        // First match claims its span; overlapping later matches are dropped.
        // Claiming runs by priority, so rebuild the text in text order.
        var claimed = new List<PiiMatch>();
        var spans = new List<(int Start, int End)>();
        foreach (var candidate in candidates)
        {
            var end = candidate.Match.Start + candidate.Match.Length;
            if (spans.Any(s => candidate.Match.Start < s.End && end > s.Start))
            {
                continue;
            }

            claimed.Add(candidate.Match);
            spans.Add((candidate.Match.Start, end));
        }

        CoverLongRuns(text, claimed, candidates.Select(c => c.Match));
        CoverLeadingDigits(text, claimed, candidates.Select(c => c.Match));
        claimed.Sort((a, b) => a.Start.CompareTo(b.Start));

        var masked = new StringBuilder(text.Length);
        var matches = new List<MaskedValue>(claimed.Count);
        var cursor = 0;
        foreach (var match in claimed)
        {
            masked.Append(text[cursor..match.Start]);
            masked.Append(TokenFor(match));
            cursor = match.Start + match.Length;

            matches.Add(new MaskedValue(
                match.Type,
                Last4Of(match),
                FingerprintOf(match),
                TokenFor(match)));
        }

        masked.Append(text[cursor..]);
        return new PiiMaskingResult(masked.ToString(), matches);
    }

    // A separated run too long to be one value may overlap shorter claims.
    // If those leave any of its digits readable, one token replaces them all,
    // widened to cover any claim that sticks out past the run.
    private static void CoverLongRuns(string text, List<PiiMatch> claimed, IEnumerable<PiiMatch> candidates)
    {
        var longRuns = candidates.Where(m =>
            m.Type == PiiType.BankAccountNumber && DigitsOf(m.RawValue).Length > LongestSingleValue);

        foreach (var run in longRuns)
        {
            var start = run.Start;
            var end = start + run.Length;
            var exposed = Enumerable.Range(start, run.Length).Any(i =>
                char.IsDigit(text[i]) && !claimed.Any(c => i >= c.Start && i < c.Start + c.Length));
            if (!exposed)
            {
                continue;
            }

            var overlapping = claimed.Where(c => c.Start < end && c.Start + c.Length > run.Start).ToList();
            foreach (var match in overlapping)
            {
                start = Math.Min(start, match.Start);
                end = Math.Max(end, match.Start + match.Length);
                claimed.Remove(match);
            }

            claimed.Add(new PiiMatch(run.Type, text[start..end], start, end - start));
        }
    }

    // A phone or address that starts inside a grouped number takes its last
    // group, and the account claim for the whole run is dropped as an overlap.
    // The phone or address claim is then widened back over the earlier groups.
    // It keeps its type, so the token still shows no digits.
    private static void CoverLeadingDigits(string text, List<PiiMatch> claimed, IEnumerable<PiiMatch> candidates)
    {
        foreach (var run in candidates.Where(m => m.Type == PiiType.BankAccountNumber))
        {
            var head = claimed.Find(c => c.Type is PiiType.Phone or PiiType.StreetAddress
                && c.Start > run.Start && c.Start < run.Start + run.Length);
            if (head is null)
            {
                continue;
            }

            var exposed = Enumerable.Range(run.Start, head.Start - run.Start).Any(i =>
                char.IsDigit(text[i]) && !claimed.Any(c => i >= c.Start && i < c.Start + c.Length));
            if (!exposed)
            {
                continue;
            }

            var end = head.Start + head.Length;
            claimed.RemoveAll(c => c.Start < end && c.Start + c.Length > run.Start);
            claimed.Add(new PiiMatch(head.Type, text[run.Start..end], run.Start, end - run.Start));
        }
    }

    /// <summary>HMAC-SHA256 over the digits only, so "123-45-6789" and
    /// "123456789" produce the same fingerprint and still match.</summary>
    public string Fingerprint(string rawValue) => Hmac(DigitsOf(ToAsciiDigits(rawValue)));

    // Emails and street addresses are matched on their lowercased text: digits
    // alone would give unrelated values the same fingerprint.
    private string FingerprintOf(PiiMatch match) => match.Type switch
    {
        PiiType.Email => Hmac(match.RawValue.ToLowerInvariant()),
        PiiType.StreetAddress => Hmac(NormalizeAddress(match.RawValue)),
        PiiType.PersonName => Hmac(NormalizeName(match.RawValue)),
        _ => Fingerprint(match.RawValue),
    };

    private static string NormalizeName(string value) =>
        Regex.Replace(value.ToLowerInvariant(), @"\s+", " ").Trim();

    private bool IsBusiness(string value) =>
        _businessName is not null && value.Trim().Equals(_businessName, StringComparison.OrdinalIgnoreCase);

    private void AddMarkedName(
        string text,
        List<(int Start, int End)> tokenSpans,
        List<(int DetectorIndex, PiiMatch Match)> candidates)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || IsBusiness(trimmed) || ExistingToken.IsMatch(trimmed))
        {
            return;
        }

        var start = text.IndexOf(trimmed, StringComparison.Ordinal);
        var end = start + trimmed.Length;
        if (start < 0 || tokenSpans.Any(t => start < t.End && end > t.Start))
        {
            return;
        }

        candidates.Add((int.MaxValue, new PiiMatch(PiiType.PersonName, trimmed, start, trimmed.Length)));
    }

    // Runs of two or three words, the longest a name token holds. One word alone is left readable:
    // a vendor called "Rent" would otherwise mask that word in every memo and account name.
    private IEnumerable<(int Start, int End)> FingerprintSpans(string text, IReadOnlyList<string> tokens)
    {
        var known = tokens
            .SelectMany(token => NameToken.Matches(token).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);
        if (known.Count == 0)
        {
            yield break;
        }

        var words = NameWord.Matches(text);
        for (var first = 0; first < words.Count; first++)
        {
            for (var last = first + 1; last < words.Count && last < first + 3; last++)
            {
                var previous = words[last - 1];
                if (!string.IsNullOrWhiteSpace(text[(previous.Index + previous.Length)..words[last].Index]))
                {
                    break;
                }

                var start = words[first].Index;
                var raw = text[start..(words[last].Index + words[last].Length)];
                foreach (var candidate in new[] { raw, raw.TrimEnd('.', '\'', '-'), Possessive.Replace(raw, string.Empty) }.Distinct())
                {
                    if (known.Contains(Hmac(NormalizeName(candidate))[..FingerprintTokenLength]))
                    {
                        yield return (start, start + candidate.Length);
                        break;
                    }
                }
            }
        }
    }

    private static readonly Regex Possessive = new(@"'[sS]\.?$", RegexOptions.Compiled);

    private static IEnumerable<(int Start, int End)> PhraseSpans(string text, string name)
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

    // Case, spacing and punctuation vary between statements for one address.
    private static string NormalizeAddress(string value) =>
        Regex.Replace(ToAsciiDigits(value).ToLowerInvariant(), @"[\s\p{P}]+", " ").Trim();

    private string Hmac(string value)
    {
        using var hmac = new HMACSHA256(_key);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    /// <summary>
    /// Masks one text, and also hides any run of words whose name token appears in
    /// <paramref name="stored"/>. For comparing only: text saved under an older name rule holds a
    /// token where the same text read today is plain.
    /// </summary>
    public string MaskLike(string text, string stored)
    {
        var tokens = NameToken.Matches(stored).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        if (tokens.Count == 0) return Mask(text).MaskedText;

        var words = Regex.Matches(text, @"\S+");
        for (var count = Math.Min(words.Count, LongestComparedName); count > 0; count--)
        {
            for (var first = 0; first + count <= words.Count; first++)
            {
                var start = words[first].Index;
                var end = words[first + count - 1].Index + words[first + count - 1].Length;
                var match = new PiiMatch(PiiType.PersonName, text[start..end], start, end - start);
                if (!tokens.Contains(FingerprintOf(match)[..FingerprintTokenLength])) continue;
                return Mask(text[..start] + TokenFor(match) + text[end..]).MaskedText;
            }
        }

        return Mask(text).MaskedText;
    }

    private string TokenFor(PiiMatch match)
    {
        var fingerprint = FingerprintOf(match)[..FingerprintTokenLength];
        var label = TypeToken.GetValueOrDefault(match.Type, UnknownTypeToken);
        var last4 = Last4Of(match);
        var visible = last4.Length > 0 ? $"****{last4} " : string.Empty;
        return $"[{label} {visible}fp:{fingerprint}]";
    }

    // Numbers keep their last four digits for display and matching. A date of
    // birth, street address, phone number or email keeps none: any readable
    // part would narrow the value down, so only the fingerprint stays.
    private static bool KeepsLast4(PiiType type) =>
        type is not (PiiType.DateOfBirth or PiiType.StreetAddress or PiiType.Phone or PiiType.Email or PiiType.PersonName);

    // A value of four digits or fewer keeps nothing either: its "last four" would be the
    // whole value (BG-151, a labeled suffix like "acct 4412"), so only the fingerprint stays.
    private static string Last4Of(PiiMatch match)
    {
        if (!KeepsLast4(match.Type))
        {
            return string.Empty;
        }
        var digits = DigitsOf(match.RawValue);
        return digits.Length > 4 ? digits[^4..] : string.Empty;
    }

    private static string ToAsciiDigits(string text) =>
        string.Create(text.Length, text, static (copy, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                copy[i] = char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c;
            }
        });

    private static string DigitsOf(string value)
    {
        var digits = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (char.IsDigit(c))
            {
                digits.Append(c);
            }
        }

        return digits.ToString();
    }
}
