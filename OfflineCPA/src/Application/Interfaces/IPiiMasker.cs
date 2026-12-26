using Domain.Pii;

namespace Application.Interfaces;

/// <summary>
/// Port for the PII masking core (ADR 0010). The statement importer and every
/// other caller pass text through <see cref="Mask"/> before persisting,
/// logging, or echoing it; detection itself stays behind this port in the
/// infrastructure adapters. Masking is non-destructive: the token keeps the
/// last four digits and a keyed fingerprint so matching still works. Use
/// <see cref="MaskDetailed"/> when storing structured matching keys (for
/// example, the statement importer in prompt 05).
/// </summary>
public interface IPiiMasker
{
    string Mask(string text);

    /// <summary>
    /// Mask for text on its way out of the books: a report, an export, the register. It also hides
    /// a person who is on the vendor list only as a token. Import keeps <see cref="Mask"/>, because
    /// matching and duplicate checks compare the text that import stored.
    /// </summary>
    string MaskForDisplay(string text) => Mask(text);

    /// <summary>
    /// For comparing only: masks a text the way <paramref name="stored"/> was masked, so text saved
    /// as a name token still matches the same words when today's rule leaves them readable.
    /// </summary>
    string MaskLike(string text, string stored) => Mask(text);

    PiiMaskingResult MaskDetailed(string text);

    /// <summary>
    /// Reloads the fingerprint key from the host key store, for after a restore swapped the key
    /// file. A key set in configuration (Pii:FingerprintKey) is never replaced. Key bytes never
    /// leave the masker.
    /// </summary>
    void Reload();
}
