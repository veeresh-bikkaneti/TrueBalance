using System.Text.RegularExpressions;
using Application.Papers.Model;
using Domain.Enums;

namespace Application.Papers;

/// <summary>
/// BG-280: a till receipt is one record, and its lines are the fields. When a receipt has no row that
/// holds both a day and a number, each line is shown as a column, so the person maps it on the same
/// layout screen as any table. It is worked out on every load and never stored, so picking another
/// kind brings the paper back as it was read.
/// </summary>
public static partial class LinesAsColumns
{
    public const string ReceiptKindId = "receipt";

    public static PaperDocument View(PaperDocument document, string? kindId)
    {
        if (kindId != ReceiptKindId || document.Format == PaperFormat.Csv || document.Lines.Count == 0
            || document.Tables.Any(t => t.Rows.Any(HoldsRecord)))
            return document;

        var headers = new List<string>();
        var cells = new List<PaperCell>();
        foreach (var line in document.Lines)
        {
            var (label, value) = Split(line.Text.Trim());
            headers.Add(Unused(label ?? $"Line {cells.Count + 1}", headers));
            cells.Add(new PaperCell(value, line.Page, line.Line, cells.Count));
        }

        return document with { Tables = new[] { new PaperTable(headers, new[] { cells }, document.Lines[0].Page) { FromLines = true } } };
    }

    /// <summary>A day in one cell and a plain number in another: the table really has one record per row.</summary>
    private static bool HoldsRecord(IReadOnlyList<PaperCell> row)
        => row.Any(c => Day().IsMatch(c.Text)) && row.Any(c => !Day().IsMatch(c.Text) && Number().IsMatch(c.Text));

    /// <summary>"Total 7.25" and "Date: 01/05/2026" carry their own label; any other line is all value.</summary>
    private static (string? Label, string Value) Split(string text)
    {
        var match = Labelled().Match(text);
        if (!match.Success) match = Trailing().Match(text);
        return match.Success
            ? (match.Groups["label"].Value.Trim(' ', ':', '.'), Plain(match.Groups["value"].Value.Trim()))
            : (null, Plain(text));
    }

    /// <summary>A till prints "$7.25"; the amount rule reads the number without the sign.</summary>
    private static string Plain(string value) => Money().IsMatch(value) ? Currency().Replace(value, "") : value;

    private static string Unused(string label, List<string> taken)
    {
        var name = label;
        for (var n = 2; taken.Contains(name); n++) name = $"{label} ({n})";
        return name;
    }

    private const string DayText = @"(\d{1,4}[/.\-]\d{1,2}[/.\-]\d{1,4}|\d{1,2} \p{L}{3,9}\.? \d{4}|\p{L}{3,9}\.? \d{1,2},? \d{4})";

    [GeneratedRegex("^" + DayText + @"\b")]
    private static partial Regex Day();

    [GeneratedRegex(@"^[-(]?\s?\p{Sc}\s?-?\d[\d.,]*\)?$")]
    private static partial Regex Money();

    [GeneratedRegex(@"\p{Sc}\s?")]
    private static partial Regex Currency();

    [GeneratedRegex(@"^\D{0,4}\d[\d.,]*\D{0,4}$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^(?<label>\p{L}[^:]{0,39}):\s+(?<value>\S.*)$")]
    private static partial Regex Labelled();

    [GeneratedRegex(@"^(?<label>.*\p{L}.*?)\s+(?<value>[-(]?\p{Sc}?\s?\d[\d.,]*[.,]\d{2}\)?|" + DayText + ")$")]
    private static partial Regex Trailing();
}
