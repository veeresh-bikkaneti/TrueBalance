using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfVehicleAnswersStore(OfflineCPADbContext db) : IVehicleAnswersStore
{
    public Task<VehicleAnswers?> GetAsync(int taxYear, CancellationToken cancellationToken = default) =>
        db.VehicleAnswers.AsNoTracking().SingleOrDefaultAsync(a => a.TaxYear == taxYear, cancellationToken);

    public async Task SaveAsync(VehicleAnswers answers, CancellationToken cancellationToken = default)
    {
        var existing = await db.VehicleAnswers.SingleOrDefaultAsync(a => a.TaxYear == answers.TaxYear, cancellationToken);
        if (existing is null)
        {
            db.VehicleAnswers.Add(answers);
        }
        else
        {
            db.Entry(existing).CurrentValues.SetValues(answers);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
