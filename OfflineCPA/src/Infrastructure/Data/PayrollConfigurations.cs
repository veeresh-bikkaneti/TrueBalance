using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data;

public sealed class PayrollRecordConfiguration : IEntityTypeConfiguration<PayrollRecord>
{
    public void Configure(EntityTypeBuilder<PayrollRecord> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Gross).HasColumnType("numeric(18,2)");
        entity.Property(e => e.Net).HasColumnType("numeric(18,2)");
        entity.HasIndex(e => e.PeriodStart);
        entity.HasIndex(e => e.PeriodEnd);
        entity.HasIndex(e => e.PostedEntryId);

        // The withholding lines belong to the record, so they are stored with it and never on their own.
        entity.OwnsMany(e => e.Withholdings, lines =>
        {
            lines.ToTable("PayrollWithholdingLines");
            lines.WithOwner().HasForeignKey("PayrollRecordId");
            lines.HasKey("Id");
            lines.Property(l => l.AccountId).IsRequired();
            lines.Property(l => l.Label).IsRequired().HasMaxLength(PayrollWithholdingLine.MaxLabel);
            lines.Property(l => l.Amount).HasColumnType("numeric(18,2)");
        });
    }
}
