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
        entity.Property(e => e.Box1Wages).HasColumnType("numeric(18,2)");
        entity.Property(e => e.Box3Wages).HasColumnType("numeric(18,2)");
        entity.Property(e => e.Box5Wages).HasColumnType("numeric(18,2)");
        entity.Property(e => e.PersonLabel).HasMaxLength(PayrollRecord.MaxPersonLabel);
        entity.HasIndex(e => e.PeriodStart);
        entity.HasIndex(e => e.PeriodEnd);
        entity.HasIndex(e => e.PayDate);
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
            lines.Property(l => l.TaxType).HasConversion<string>();
            lines.Property(l => l.Side).HasConversion<string>();
        });
    }
}

public sealed class PayrollTaxPaymentConfiguration : IEntityTypeConfiguration<PayrollTaxPayment>
{
    public void Configure(EntityTypeBuilder<PayrollTaxPayment> entity)
    {
        entity.ToTable("PayrollTaxPayments");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Form).HasConversion<string>().IsRequired();
        entity.HasIndex(e => e.PostedEntryId);

        entity.OwnsMany(e => e.Lines, lines =>
        {
            lines.ToTable("PayrollTaxPaymentLines");
            lines.WithOwner().HasForeignKey("PayrollTaxPaymentId");
            lines.HasKey("Id");
            lines.Property(l => l.AccountId).IsRequired();
            lines.Property(l => l.Amount).HasColumnType("numeric(18,2)");
        });
    }
}
