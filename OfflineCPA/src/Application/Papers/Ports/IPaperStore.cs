using Domain.Entities;

namespace Application.Papers.Ports;

/// <summary>Port for the paper inbox records: one row per dropped file, with its five stage states.</summary>
public interface IPaperStore
{
    Task AddAsync(PaperRecord paper, CancellationToken ct = default);

    Task<PaperRecord?> FindAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<PaperRecord>> ListAsync(CancellationToken ct = default);

    /// <summary>Removes one inbox row. Only the no-text tax form refusal calls this.</summary>
    Task RemoveAsync(Guid id, CancellationToken ct = default)
        => throw new NotSupportedException("This paper store cannot remove papers.");

    Task SaveChangesAsync(CancellationToken ct = default);
}
