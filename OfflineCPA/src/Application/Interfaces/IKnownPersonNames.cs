namespace Application.Interfaces;

/// <summary>
/// Person names the open books already store. Empty when the masker has no book
/// (a log line, for example). The masker reads this on each pass.
/// </summary>
public interface IKnownPersonNames
{
    IReadOnlyList<string> Current();
}
