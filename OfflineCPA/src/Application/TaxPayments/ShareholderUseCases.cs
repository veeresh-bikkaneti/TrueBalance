using Application.Interfaces;
using Domain.Entities;
using Domain.Ledger;

namespace Application.TaxPayments;

/// <summary>Adds a shareholder name for an S corporation payment (TD-038). The name is masked like a vendor name.</summary>
public sealed class ShareholderUseCases(IShareholderStore shareholders, IPiiMasker masker, IClock clock)
{
    public const int MaxNameLength = 400;

    public async Task<ShareholderRow> AddAsync(string? name, CancellationToken ct = default)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new LedgerRuleException("Enter the shareholder's name.");
        var masked = masker.Mask(trimmed);
        if (masked.Length > MaxNameLength) masked = masked[..MaxNameLength];

        var existing = (await shareholders.ListAsync(ct))
            .FirstOrDefault(s => s.Name.Equals(masked, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return new ShareholderRow(existing.Id, existing.Name);

        var shareholder = new Shareholder { Id = Guid.NewGuid(), Name = masked, CreatedUtc = clock.UtcNow };
        await shareholders.AddAsync(shareholder, ct);
        await shareholders.SaveChangesAsync(ct);
        return new ShareholderRow(shareholder.Id, shareholder.Name);
    }
}
