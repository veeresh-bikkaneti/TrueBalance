using Domain.Entities;

namespace Application.Interfaces;

public interface ICostOfGoodsStore
{
    Task<CostOfGoodsAnswers?> GetAsync(int taxYear, CancellationToken cancellationToken = default);
    Task SaveAsync(CostOfGoodsAnswers answers, CancellationToken cancellationToken = default);
}
