using System.Security.Cryptography;
using System.Text;
using Domain.Enums;

namespace Application.Papers;

/// <summary>
/// The layout fingerprint of a paper: a SHA-256 over the format, the column count
/// and the normalized header labels (trimmed, lower case, digits replaced by '#').
/// Never over values, so the same layout with different numbers matches.
/// </summary>
public static class PapersFingerprint
{
    public static string Compute(PaperFormat format, IReadOnlyList<string> headers)
    {
        var sb = new StringBuilder();
        sb.Append(format.ToString().ToLowerInvariant());
        sb.Append('|');
        sb.Append(headers.Count);
        sb.Append('|');
        sb.Append(string.Join('|', headers.Select(Normalize)));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    public static string Normalize(string header)
    {
        var chars = header.Trim().ToLowerInvariant().Select(c => char.IsDigit(c) ? '#' : c);
        return new string(chars.ToArray());
    }
}
