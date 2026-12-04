using Domain.Entities;

namespace Application.Interfaces;

public interface IBookSettingsStore
{
    Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Upserts the one settings row (its id is always <see cref="BookSettings.SingleId"/>). Read-only fakes may leave the default.</summary>
    Task SaveAsync(BookSettings settings, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
