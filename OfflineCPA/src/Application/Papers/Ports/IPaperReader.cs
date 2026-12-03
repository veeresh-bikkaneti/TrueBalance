using Application.Papers.Model;

namespace Application.Papers.Ports;

/// <summary>
/// Port for one file format reader. An adapter turns a file's bytes into the
/// neutral <see cref="PaperDocument"/>; it never opens a network connection and
/// never keeps raw bytes in the model. The reader is chosen by extension and
/// must check the file's first bytes before reading.
/// </summary>
public interface IPaperReader
{
    bool SupportsExtension(string extension);

    /// <exception cref="PaperReadException">The file could not be read as this format.</exception>
    Task<PaperDocument> ReadAsync(Stream content, string extension, CancellationToken cancellationToken = default);
}

/// <summary>
/// Carries only a fixed sentence or a page/row number, never a value read from the file.
/// </summary>
public sealed class PaperReadException : Exception
{
    public PaperReadException(string reason) : base(reason)
    {
    }
}
