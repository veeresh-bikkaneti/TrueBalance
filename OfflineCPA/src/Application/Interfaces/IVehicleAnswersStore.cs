using Domain.Entities;

namespace Application.Interfaces;

public interface IVehicleAnswersStore
{
    Task<VehicleAnswers?> GetAsync(int taxYear, CancellationToken cancellationToken = default);
    Task SaveAsync(VehicleAnswers answers, CancellationToken cancellationToken = default);
}
