using Application.Interfaces;
using Domain.Entities;

namespace Application.Ledger;

/// <summary>
/// BG-010: the years whose books are locked, oldest first. Purging an original is only offered for a
/// locked year, and the ledger's own namespace answers that question so no other module has to hold
/// a period or read the ledger store itself.
/// </summary>
public sealed class GetLockedYears(ILedgerStore ledger)
{
    public async Task<IReadOnlyList<int>> HandleAsync(CancellationToken ct = default)
    {
        var years = new SortedSet<int>();
        foreach (var period in (await ledger.ListPeriodsAsync(ct)).Where(period => period.IsLocked))
        {
            for (var year = period.StartDate.Year; year <= period.EndDate.Year; year++)
            {
                years.Add(year);
            }
        }

        return years.ToList();
    }
}
