namespace Domain.Entities;

/// <summary>
/// A person who owns an S corporation. TD-038 needs only the name (stored and masked like <see cref="Vendor.Name"/>);
/// TD-037 extends this record.
/// </summary>
public class Shareholder
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public DateTime CreatedUtc { get; set; }
}
