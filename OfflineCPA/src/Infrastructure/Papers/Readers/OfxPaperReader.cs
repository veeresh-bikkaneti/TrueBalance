using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Enums;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// OFX/QFX papers, moved from the old OFX statement importer. A tolerant tag scan
/// of STMTTRN blocks, so SGML (unclosed tags) and XML files both work. One
/// table with fixed headers; account ids are never touched.
/// </summary>
public sealed class OfxPaperReader : IPaperReader
{
    private static readonly string[] FixedHeaders = { "Date", "Description", "Amount" };

    public bool SupportsExtension(string extension)
        => extension.Equals(".ofx", StringComparison.OrdinalIgnoreCase)
           || extension.Equals(".qfx", StringComparison.OrdinalIgnoreCase);

    public async Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken cancellationToken = default)
    {
        if (!SupportsExtension(extension))
        {
            throw new PaperReadException("Only .ofx and .qfx are read by this reader.");
        }

        using var timeout = PaperReaderGuard.LinkedTimeout(cancellationToken);
        var bytes = await PaperReaderGuard.ReadCappedAsync(content, timeout.Token);
        PaperReaderGuard.RequireNotBinary(bytes, "The file does not start like OFX text, so it was refused.");
        return Read(PaperReaderGuard.ReadText(bytes), timeout.Token);
    }

    internal static PaperDocument Read(string text, CancellationToken cancellationToken)
    {
        // One file is read into one account, so mixed accounts are refused.
        if (Regex.Count(text, "<(CC)?STMTRS>", RegexOptions.IgnoreCase) > 1)
        {
            throw new PaperReadException("The file holds more than one account; export one account at a time.");
        }

        var blocks = Regex.Split(text, "<STMTTRN>", RegexOptions.IgnoreCase);
        var rows = new List<IReadOnlyList<PaperCell>>();
        for (var i = 1; i < blocks.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var block = Regex.Split(blocks[i], "</STMTTRN>|</BANKTRANLIST>", RegexOptions.IgnoreCase)[0];
            string Tag(string name)
                => WebUtility.HtmlDecode(
                    Regex.Match(block, $@"<{name}>([^<\r\n]*)", RegexOptions.IgnoreCase).Groups[1].Value).Trim();

            var posted = Tag("DTPOSTED");
            var date = PaperValues.Date(posted.Length >= 8 ? posted[..8] : posted, "yyyyMMdd", i);
            var description = string.Join(' ', new[] { Tag("NAME"), Tag("MEMO") }.Where(s => s.Length > 0));
            var amount = PaperValues.Amount(Tag("TRNAMT"), i);
            rows.Add(new PaperCell[]
            {
                new(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), 1, i, 0),
                new(description, 1, i, 1),
                new(amount.ToString("0.00", CultureInfo.InvariantCulture), 1, i, 2),
            });
        }

        return new PaperDocument(PaperFormat.Ofx, Array.Empty<PaperLine>(),
            new[] { new PaperTable(FixedHeaders, rows, 1) }, Array.Empty<string>()) { PageCount = 1 };
    }
}
