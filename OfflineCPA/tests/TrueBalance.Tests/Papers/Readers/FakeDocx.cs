using System.IO.Compression;
using System.Text;

namespace TrueBalance.Tests.Papers.Readers;

/// <summary>Builds tiny fake .docx packages (zips) inside the test; no real paper is ever used.</summary>
internal static class FakeDocx
{
    private const string ContentTypes = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
        </Types>
        """;

    private const string Rels = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
        </Relationships>
        """;

    public static byte[] WithBody(string bodyInner)
        => Zip(("[Content_Types].xml", ContentTypes), ("_rels/.rels", Rels),
            ("word/document.xml", Document(bodyInner)));

    public static byte[] WithoutDocumentPart()
        => Zip(("[Content_Types].xml", ContentTypes), ("_rels/.rels", Rels), ("word/other.xml", "<x/>"));

    public static string Paragraph(string text)
        => $"""<w:p><w:r><w:t xml:space="preserve">{text}</w:t></w:r></w:p>""";

    public static string Table(params string[][] rows)
    {
        var builder = new StringBuilder("<w:tbl>");
        foreach (var row in rows)
        {
            builder.Append("<w:tr>");
            foreach (var cell in row)
            {
                builder.Append($"<w:tc><w:p><w:r><w:t xml:space=\"preserve\">{cell}</w:t></w:r></w:p></w:tc>");
            }

            builder.Append("</w:tr>");
        }

        return builder.Append("</w:tbl>").ToString();
    }

    /// <summary>A package with the given number of extra junk entries, to cross the entry cap.</summary>
    public static byte[] WithExtraEntries(int extraEntries)
    {
        var entries = new List<(string, string)>
        {
            ("[Content_Types].xml", ContentTypes), ("_rels/.rels", Rels), ("word/document.xml", Document("<w:p/>")),
        };
        for (var i = 0; i < extraEntries; i++)
        {
            entries.Add(($"junk/file{i}.txt", "x"));
        }

        return Zip(entries.ToArray());
    }

    /// <summary>A package whose single entry claims more than 50 MB uncompressed (deflated, so the file stays tiny).</summary>
    public static byte[] WithHugeEntry()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", ContentTypes);
            Add(zip, "_rels/.rels", Rels);
            Add(zip, "word/document.xml", Document("<w:p/>"));
            var entry = zip.CreateEntry("word/big.bin", CompressionLevel.Optimal);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            var zeros = new string('0', 1024 * 1024);
            for (var i = 0; i < 50; i++)
            {
                writer.Write(zeros);
            }

            writer.Write("x"); // 50 MB + 1 byte uncompressed
        }

        return stream.ToArray();
    }

    /// <summary>
    /// A package whose big entry declares 1 byte uncompressed in the central
    /// directory but decompresses past 50 MB, so the declared sizes lie.
    /// </summary>
    public static byte[] WithLyingEntrySize()
    {
        var bytes = WithHugeEntry();
        for (var i = 0; i + 4 <= bytes.Length; i++)
        {
            if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x01 && bytes[i + 3] == 0x02)
            {
                BitConverter.GetBytes(1).CopyTo(bytes, i + 24); // central directory: uncompressed size
            }
        }

        return bytes;
    }

    private static string Document(string bodyInner)
        => $"""
           <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
           <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
             <w:body>{bodyInner}<w:sectPr/></w:body>
           </w:document>
           """;

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                Add(zip, name, content);
            }
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
