using Domain.Ledger;

namespace Application.Ledger;

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyList<IDomainEvent> events, string localUserId, DateTime occurredAtUtc, CancellationToken ct = default);
}
