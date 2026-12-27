using Domain.Enums;

namespace Domain.Ledger;

/// <summary>
/// Available: previous balance plus amount equals this balance. Owed: previous minus amount.
/// Either file order counts.
/// </summary>
public static class RunningBalance
{
    public static BalanceMeaning Resolve(BalanceMeaning meaning, AccountType? accountType)
        => meaning != BalanceMeaning.FromAccountType ? meaning
            : accountType == AccountType.Liability ? BalanceMeaning.Owed : BalanceMeaning.Available;

    /// <summary>
    /// BG-286: lines at the top with no balance (one typed in by hand, say) sit outside the printed
    /// chain. They are left out, so they can never hide a printed balance that does not add up.
    /// Nothing proves those lines either, so <see cref="Check"/> can fail with them but never pass.
    /// </summary>
    public static List<(decimal Amount, decimal? Balance)> Printed(IReadOnlyList<(decimal Amount, decimal? Balance)> rows)
        => rows.SkipWhile(r => r.Balance is null).ToList();

    /// <param name="meaning">Already resolved: Available or Owed.</param>
    public static BalanceCheck Check(IReadOnlyList<(decimal Amount, decimal? Balance)> rows, BalanceMeaning meaning)
    {
        var unproven = rows.Count;
        rows = Printed(rows);
        unproven -= rows.Count;
        if (rows.Count < 2 || rows.Any(r => r.Balance is null)) return BalanceCheck.NotAvailable;
        var direction = meaning switch
        {
            BalanceMeaning.Available => 1,
            BalanceMeaning.Owed => -1,
            _ => throw new ArgumentOutOfRangeException(nameof(meaning))
        };
        // step 1: the row above is older. step -1: the row below is older.
        bool Holds(int step, int sign) => Enumerable.Range(step > 0 ? 1 : 0, rows.Count - 1)
            .All(i => rows[i - step].Balance + direction * sign * rows[i].Amount == rows[i].Balance);
        if (!Holds(1, 1) && !Holds(-1, 1)) return BalanceCheck.Failed;
        // If the opposite signs fit too (two equal fees, say), the balance proves nothing.
        return unproven > 0 || Holds(1, -1) || Holds(-1, -1) ? BalanceCheck.NotAvailable : BalanceCheck.Passed;
    }

    /// <summary>
    /// BG-159: when the account kind is not yet known (preview before the bank pick),
    /// try both directions. A card balance runs opposite to a bank balance (Owed vs
    /// Available); a consistent card CSV must not warn just because the Available
    /// direction fails. Pass when either direction holds cleanly; fail only when
    /// neither does.
    /// </summary>
    public static BalanceCheck CheckEitherDirection(IReadOnlyList<(decimal Amount, decimal? Balance)> rows)
    {
        if (rows.Count < 2 || rows.Any(r => r.Balance is null)) return BalanceCheck.NotAvailable;
        var available = Check(rows, BalanceMeaning.Available);
        var owed = Check(rows, BalanceMeaning.Owed);
        if (available == BalanceCheck.Passed || owed == BalanceCheck.Passed) return BalanceCheck.Passed;
        if (available == BalanceCheck.Failed && owed == BalanceCheck.Failed) return BalanceCheck.Failed;
        return BalanceCheck.NotAvailable;
    }
}
