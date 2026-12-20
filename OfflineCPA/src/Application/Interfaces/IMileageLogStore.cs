using Domain.Entities;

namespace Application.Interfaces;

public interface IMileageLogStore
{
    Task AddAsync(MileageLogEntry entry, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MileageLogEntry>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>BG-187: removes one trip. The caller guards the year lock first.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
