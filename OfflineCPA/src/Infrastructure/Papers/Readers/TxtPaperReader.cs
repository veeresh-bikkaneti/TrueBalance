using Application.Papers.Headers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Enums;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// Plain text papers: every line becomes a line. When at least five lines share
/// the same gaps of two or more spaces, one fixed-width table is guessed too.
/// Tabs say where the columns are, so two tabbed lines of one width are enough.
/// </summary>
public sealed class TxtPaperReader : IPaperReader
{
    private const int MinLinesSharingGaps = 5;
    private const int MinGapSpaces = 2;

    public bool SupportsExtension(string extension)
        => extension.Equals(".txt", StringComparison.OrdinalIgnoreCase);

    public async Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        if (!SupportsExtension(extension))
        {
            throw new PaperReadException("Only .txt is read by this reader.");
        }

        using var timeout = PaperReaderGuard.LinkedTimeout(cancellationToken);
        var bytes = await PaperReaderGuard.ReadCappedAsync(content, timeout.Token);
        PaperReaderGuard.RequireNotBinary(bytes, "The file does not start like text, so it was refused.");
        return Read(PaperReaderGuard.ReadText(bytes), timeout.Token);
    }

    internal static PaperDocument Read(string text, CancellationToken cancellationToken)
    {
        var rawLines = text.Split('\n');
        var lines = new List<PaperLine>();
        var numbered = new List<(int Number, string Text)>();
        for (var i = 0; i < rawLines.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = rawLines[i].TrimEnd('\r');
            if (line.Trim().Length == 0)
            {
                continue;
            }

            numbered.Add((i + 1, line));
            lines.Add(new PaperLine(line.Trim(), 1, i + 1));
        }

        var tables = new List<PaperTable>();
        var guess = TabTable(numbered) ?? GuessFixedWidthTable(numbered);
        if (guess is not null)
        {
            tables.Add(guess);
        }

        return new PaperDocument(PaperFormat.Text, lines, tables, HeaderRows.Warnings(tables)) { PageCount = 1 };
    }

    private static PaperTable? TabTable(List<(int Number, string Text)> numbered)
    {
        var members = numbered.Where(line => line.Text.Contains('\t'))
            .GroupBy(line => line.Text.Split('\t').Length)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault()?.ToList();
        return members is { Count: >= 2 }
            ? BuildTable(numbered, members, text => text.Split('\t').Select(cell => cell.Trim()))
            : null;
    }

    private static PaperTable? GuessFixedWidthTable(List<(int Number, string Text)> numbered)
    {
        PaperTable? best = null;
        var bestCount = 0;
        foreach (var group in numbered.GroupBy(line => string.Join(',', Boundaries(line.Text))))
        {
            var members = group.ToList();
            var boundaries = Boundaries(members[0].Text);
            if (boundaries.Length < 2 || members.Count < MinLinesSharingGaps || members.Count <= bestCount)
            {
                continue;
            }

            best = BuildTable(numbered, members, text => Cut(text, boundaries));
            bestCount = members.Count;
        }

        return best;
    }

    private static PaperTable BuildTable(
        List<(int Number, string Text)> numbered, List<(int Number, string Text)> members,
        Func<string, IEnumerable<string>> cut)
    {
        var loose = numbered.Except(members)
            .Select(line => new PaperCell(line.Text.Trim(), 1, line.Number, 0)).ToList();
        var rows = new List<IReadOnlyList<PaperCell>>();
        for (var i = 0; i < members.Count; i++)
        {
            var cells = cut(members[i].Text)
                .Select((text, column) => new PaperCell(text, 1, members[i].Number, column))
                .ToList();
            rows.Add(cells);
        }

        return HeaderRows.ToTable(rows, 1, PaperValues.Checks, loose);
    }

    /// <summary>Field starts: position 0, plus every position that follows a run of at least two spaces.</summary>
    private static int[] Boundaries(string line)
    {
        var boundaries = new List<int> { 0 };
        for (var i = MinGapSpaces; i < line.Length; i++)
        {
            if (line[i] != ' ' && line[i - 1] == ' ' && line[i - MinGapSpaces] == ' ')
            {
                boundaries.Add(i);
            }
        }

        return boundaries.ToArray();
    }

    private static List<string> Cut(string line, int[] boundaries)
    {
        var cells = new List<string>(boundaries.Length);
        for (var i = 0; i < boundaries.Length; i++)
        {
            var start = boundaries[i];
            var end = i + 1 < boundaries.Length ? boundaries[i + 1] : line.Length;
            cells.Add(line[start..Math.Min(end, line.Length)].Trim());
        }

        return cells;
    }
}
