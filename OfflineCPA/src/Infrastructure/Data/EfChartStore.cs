using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfChartStore(OfflineCPADbContext db) : IChartStore
{
    public async Task<IReadOnlyList<Account>> ListAsync(CancellationToken ct = default)
        => await db.Accounts.AsNoTracking().ToListAsync(ct);

    public async Task AddAsync(Account account, CancellationToken ct = default)
    {
        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetKindAsync(Guid accountId, Domain.Enums.AccountKind kind, CancellationToken ct = default)
    {
        var account = await db.Accounts.SingleAsync(a => a.Id == accountId, ct);
        account.Kind = kind;
        if (account.Type == Domain.Enums.AccountType.Expense) account.IsMeals = kind == Domain.Enums.AccountKind.Meals;
        await db.SaveChangesAsync(ct);
    }
}
