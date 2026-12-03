using Application.Papers.Model;
using Application.Papers.Ports;

namespace TrueBalance.Tests.Papers.Readers;

internal static class ReaderTestHost
{
    public static Task<PaperDocument> ReadAsync(IPaperReader reader, byte[] bytes, string extension)
        => reader.ReadAsync(new MemoryStream(bytes), extension, CancellationToken.None);

    public static async Task<PaperReadException> RefusedAsync(IPaperReader reader, byte[] bytes, string extension)
        => await Assert.ThrowsAsync<PaperReadException>(() => ReadAsync(reader, bytes, extension));
}
