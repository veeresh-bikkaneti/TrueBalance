using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfCostOfGoodsStore(OfflineCPADbContext db) : ICostOfGoodsStore
{
    public Task<CostOfGoodsAnswers?> GetAsync(int taxYear, CancellationToken cancellationToken = default) =>
        db.CostOfGoodsAnswers.AsNoTracking().SingleOrDefaultAsync(a => a.TaxYear == taxYear, cancellationToken);

    public async Task SaveAsync(CostOfGoodsAnswers answers, CancellationToken cancellationToken = default)
    {
        var existing = await db.CostOfGoodsAnswers.SingleOrDefaultAsync(a => a.TaxYear == answers.TaxYear, cancellationToken);
        if (existing is null)
        {
            db.CostOfGoodsAnswers.Add(answers);
        }
        else
        {
            db.Entry(existing).CurrentValues.SetValues(answers);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
