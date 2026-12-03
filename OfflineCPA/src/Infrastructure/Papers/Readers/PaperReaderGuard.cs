using System.Text;

using Application.Papers.Ports;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// The guard every paper reader shares: the extension, the file's first bytes,
/// the existing 20 MB cap and the 30-second stop. Every refusal is a fixed
/// sentence; none of them quotes the file.
/// </summary>
internal static class PaperReaderGuard
{
    /// <summary>The same cap the upload vault enforces.</summary>
    public const long MaxBytes = 20 * 1024 * 1024;

    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] ZipSignature = { 0x50, 0x4B, 0x03, 0x04 }; // "PK\x03\x04"

    /// <summary>Links the caller's token to the 30-second stop every reader runs under.</summary>
    public static CancellationTokenSource LinkedTimeout(CancellationToken cancellationToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(ReadTimeout);
        return source;
    }

    /// <summary>Reads the whole stream and refuses anything past the cap. The stream stays open.</summary>
    public static async Task<byte[]> ReadCappedAsync(Stream content, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        long total = 0;
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > MaxBytes)
            {
                throw new PaperReadException("The file exceeds the 20 MB size limit.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    /// <summary>Decodes text with the byte-order mark honored, UTF-8 otherwise.</summary>
    public static string ReadText(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes, writable: false), Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public static void RequireFirstBytes(byte[] bytes, byte[] expected, string refusal)
    {
        if (bytes.Length < expected.Length || !bytes.AsSpan(0, expected.Length).SequenceEqual(expected))
        {
            throw new PaperReadException(refusal);
        }
    }

    /// <summary>Refuses the PDF and zip signatures, so a renamed binary is never read as text.</summary>
    public static void RequireNotBinary(byte[] bytes, string refusal)
    {
        var head = bytes.AsSpan(0, Math.Min(bytes.Length, Math.Max(PdfSignature.Length, ZipSignature.Length)));
        if (head.StartsWith(PdfSignature) || head.StartsWith(ZipSignature))
        {
            throw new PaperReadException(refusal);
        }
    }
}
