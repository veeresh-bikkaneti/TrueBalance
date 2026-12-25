using System.Globalization;
using System.Text;

namespace TrueBalance.Tests.Papers.Readers;

/// <summary>Builds tiny fake PDFs inside the test; no real paper is ever used.</summary>
internal static class FakePdf
{
    /// <summary>One page whose text layer holds the given words at (x, y).</summary>
    public static byte[] WithWords(params (double X, double Y, string Text)[] words)
    {
        var content = new StringBuilder("BT /F1 10 Tf ");
        foreach (var (x, y, text) in words)
        {
            content.Append(FormattableString.Invariant($"1 0 0 1 {x} {y} Tm ({Escape(text)}) Tj "));
        }

        content.Append("ET");
        return Build(content.ToString());
    }

    /// <summary>One page with an empty content stream: a scan, no text layer.</summary>
    public static byte[] NoTextLayer() => Build("BT /F1 10 Tf ET");

    private static string Escape(string text)
        => text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    /// <summary>One content stream per page, words placed as in <see cref="WithWords"/>.</summary>
    public static byte[] WithPages(params (double X, double Y, string Text)[][] pages)
        => Build(pages.Select(words => string.Concat(words.Select(w =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"BT /F1 10 Tf {w.X} {w.Y} Td ({Escape(w.Text)}) Tj ET\n")))).ToArray());

    private static byte[] Build(params string[] contents)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            // Objects: 1 catalog, 2 page tree, 3 font, then a page and its content for each page.
            $"<< /Type /Pages /Kids [{string.Join(' ', contents.Select((_, i) => $"{4 + i * 2} 0 R"))}] /Count {contents.Length} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        for (var i = 0; i < contents.Length; i++)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + i * 2} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(contents[i])} >>\nstream\n{contents[i]}\nendstream");
        }

        using var stream = new MemoryStream();
        var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        writer.Write("%PDF-1.4\n");
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(stream.Position);
            writer.Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = stream.Position;
        writer.Write($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            writer.Write(FormattableString.Invariant($"{offset:0000000000} 00000 n \n"));
        }

        writer.Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        writer.Flush();
        return stream.ToArray();
    }
}
