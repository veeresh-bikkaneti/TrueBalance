namespace Application.Interfaces;

/// <summary>
/// Person names the open books already store. Empty when the masker has no book
/// (a log line, for example). The masker reads this on each pass.
/// </summary>
public interface IKnownPersonNames
{
    IReadOnlyList<string> Current();

    /// <summary>
    /// Vendor name tokens ([NAME fp:...]) the books store in place of a name. Text leaving the
    /// books is matched against their fingerprints, so the name itself is never kept.
    /// </summary>
    IReadOnlyList<string> Tokens() => [];

    /// <summary>Drops the kept tokens, for after a vendor was saved.</summary>
    void Refresh() { }
}
