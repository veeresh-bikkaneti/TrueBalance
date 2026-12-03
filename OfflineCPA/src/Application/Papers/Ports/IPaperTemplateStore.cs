using Domain.Entities;
using Domain.Enums;

namespace Application.Papers.Ports;

/// <summary>Port for saved paper templates. Templates replace the old CSV profiles.</summary>
public interface IPaperTemplateStore
{
    Task<PaperTemplate?> FindAsync(Guid id, CancellationToken ct = default);

    Task<PaperTemplate?> FindByFingerprintAsync(string kindId, PaperFormat format, string fingerprint, CancellationToken ct = default);

    Task<IReadOnlyList<PaperTemplate>> ListByKindAsync(string kindId, CancellationToken ct = default);

    Task AddAsync(PaperTemplate template, CancellationToken ct = default);

    Task DeleteAsync(Guid id, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
