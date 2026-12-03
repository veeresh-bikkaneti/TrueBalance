using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data;

public sealed class ExpenseRecordConfiguration : IEntityTypeConfiguration<ExpenseRecord>
{
    public void Configure(EntityTypeBuilder<ExpenseRecord> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.PaidTo).IsRequired().HasMaxLength(ExpenseRecord.MaxText);
        entity.Property(e => e.Purpose).IsRequired().HasMaxLength(ExpenseRecord.MaxText);
        entity.Property(e => e.Amount).HasColumnType("numeric(18,2)");
        entity.HasIndex(e => e.Date);
        entity.HasIndex(e => e.Status);
        entity.HasIndex(e => e.SourcePaperId);
        entity.HasIndex(e => e.CreditAccountId);
        entity.HasIndex(e => e.MatchedStagedRowId);
        entity.HasIndex(e => e.MatchedEntryId);
    }
}
