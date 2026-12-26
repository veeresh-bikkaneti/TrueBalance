using Application.Interfaces;
using Application.Vendors;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Vendors;

public sealed class EfVendorStore(OfflineCPADbContext db, IKnownPersonNames? knownNames = null) : IVendorStore
{
    public async Task<IReadOnlyList<Vendor>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Vendors.OrderBy(v => v.Name).ThenBy(v => v.Id).ToListAsync(cancellationToken);

    public Task<Vendor?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Vendors.FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public Task<Vendor?> FindByFingerprintAsync(string fingerprint, CancellationToken cancellationToken = default) =>
        db.Vendors.FirstOrDefaultAsync(v => v.TaxIdFingerprint == fingerprint, cancellationToken);

    public async Task AddAsync(Vendor vendor, CancellationToken cancellationToken = default) =>
        await db.Vendors.AddAsync(vendor, cancellationToken);

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        await db.SaveChangesAsync(cancellationToken);
        knownNames?.Refresh();
    }
}
