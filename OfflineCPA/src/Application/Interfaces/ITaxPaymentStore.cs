using Domain.Entities;

namespace Application.Interfaces;

/// <summary>Tax payments (TD-038). The use case runs a save inside the same transaction as the ledger work.</summary>
public interface ITaxPaymentStore
{
    Task<IReadOnlyList<TaxPayment>> ListAsync(int taxYear, CancellationToken ct = default);
    Task<TaxPayment?> FindAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(TaxPayment payment, CancellationToken ct = default);
    void Remove(TaxPayment payment);
    Task SaveChangesAsync(CancellationToken ct = default);
}
