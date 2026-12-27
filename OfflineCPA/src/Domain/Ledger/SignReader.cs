using Domain.Enums;

namespace Domain.Ledger;

/// <param name="Check">What a person may be told. Never Passed while a row went unproven.</param>
/// <param name="Meaning">How the printed balance was read.</param>
/// <param name="Fits">False when the printed balances contradict the amounts as read.</param>
/// <param name="PrintedProven">The rows that do print a balance add up, whatever sits above them.</param>
/// <param name="SignsSwapped">The balances only add up with money in and money out turned around.</param>
/// <param name="Unproven">Rows at the top with no balance.</param>
public sealed record SignReading(
    BalanceCheck Check, BalanceMeaning Meaning, bool Fits, bool PrintedProven, bool SignsSwapped, int Unproven);

/// <summary>
/// The one place that asks "do these signs fit the printed balances?". The Paper inbox and the
/// import route both ask here, so they can never give two answers about the same file.
/// </summary>
public static class SignReader
{
    /// <param name="saved">What the layout says; FromAccountType leaves it to the account.</param>
    /// <param name="accountType">Null until the person picks an account.</param>
    public static SignReading Read(IReadOnlyList<(decimal Amount, decimal? Balance)> rows, BalanceMeaning saved, AccountType? accountType)
    {
        var meaning = RunningBalance.Resolve(saved, accountType);
        var other = meaning == BalanceMeaning.Owed ? BalanceMeaning.Available : BalanceMeaning.Owed;
        var printed = RunningBalance.Printed(rows);
        var check = RunningBalance.Check(rows, meaning);
        var fits = check != BalanceCheck.Failed;
        // Turning every sign around is the same sum as reading the balance the other way.
        var swapped = !fits && RunningBalance.Check(printed, other) == BalanceCheck.Passed;
        // BG-159: with no account picked, a healthy card file and a swapped bank file look alike.
        // So nothing is called passed until the person picks one. Balances that fit neither way still fail.
        if (accountType is null && (swapped || check == BalanceCheck.Passed)) check = BalanceCheck.NotAvailable;
        return new SignReading(check, meaning, fits,
            RunningBalance.Check(printed, meaning) == BalanceCheck.Passed, swapped, rows.Count - printed.Count);
    }
}
