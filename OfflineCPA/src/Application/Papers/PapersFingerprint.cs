using System.Security.Cryptography;
using System.Text;
using Application.Papers.Model;
using Domain.Enums;

namespace Application.Papers;

/// <summary>
/// The layout fingerprint of a paper: a SHA-256 over the format, the column count
/// and the normalized header labels (trimmed, lower case, digits replaced by '#').
/// Never over values, so the same layout with different numbers matches.
/// </summary>
public static class PapersFingerprint
{
    /// <summary>
    /// A table's layout, taken from the labels it really carries. BG-214: a table whose labels were
    /// made up ("Column 1..N") hashes as the format and the column count with no header, so the
    /// wording a reader invents can never become a saved layout's identity, and two headerless
    /// papers of the same width still match one another.
    /// </summary>
    public static string Compute(PaperFormat format, PaperTable table)
        => table.HeadersDetected
            ? Compute(format, table.Headers)
            : ComputeHeaderless(format, table.Headers.Count);

    /// <summary>The shape used when a paper carries no header line: its format and its column count.</summary>
    public static string ComputeHeaderless(PaperFormat format, int columnCount)
    {
        var sb = new StringBuilder();
        sb.Append(format.ToString().ToLowerInvariant());
        sb.Append("|noheader:");
        sb.Append(columnCount);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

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
