namespace Application.Uploads;

/// <summary>
/// Counts wrong passphrase tries and wrong recovery-code tries in memory, separately.
/// After three wrong answers on one count, each new try on that count waits.
/// A right answer resets that count. Restarting the app resets both.
/// </summary>
public interface IWrongTryThrottle
{
    /// <summary>Seconds to wait before the passphrase may be checked, or null when it may be checked now.</summary>
    int? PassphraseWaitSeconds();

    /// <summary>Seconds to wait before the recovery code may be checked, or null when it may be checked now.</summary>
    int? RecoveryWaitSeconds();

    void PassphraseFailed();

    void PassphraseSucceeded();

    void RecoveryFailed();

    void RecoverySucceeded();
}

/// <summary>The one sentence a slowed route returns. The clock in it is the remaining wait.</summary>
public static class WrongTryWait
{
    public static string Message(int seconds)
    {
        var whole = Math.Max(0, seconds);
        return $"That didn't match. After 3 wrong tries, each try waits longer. Try again in {whole / 60}:{whole % 60:00}.";
    }
}
