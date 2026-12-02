namespace TrueBalance.Desktop;

/// <summary>The command line, parsed once at start.</summary>
public sealed record AppArgs(bool IsSelfTest)
{
    public const string SelfTestFlag = "--self-test";

    public static AppArgs Parse(IEnumerable<string> args) =>
        new(args.Contains(SelfTestFlag, StringComparer.Ordinal));
}
