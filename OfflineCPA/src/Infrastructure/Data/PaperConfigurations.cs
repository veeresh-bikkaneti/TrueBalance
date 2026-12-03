using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data;

public sealed class PaperTemplateConfiguration : IEntityTypeConfiguration<PaperTemplate>
{
    public void Configure(EntityTypeBuilder<PaperTemplate> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
        entity.Property(e => e.KindId).IsRequired().HasMaxLength(50);
        // SHA-256 hex, 64 chars; null for templates migrated from CSV profiles.
        entity.Property(e => e.LayoutFingerprint).HasMaxLength(64);
        // The JSON columns (FieldMapJson, OptionsJson) carry no max length on
        // purpose: the provider default store type is then TEXT on both stores
        // (Postgres "text", SQLite "TEXT"), never a truncated varchar.
        entity.HasIndex(e => new { e.KindId, e.Format, e.LayoutFingerprint });
    }
}

public sealed class PaperRecordConfiguration : IEntityTypeConfiguration<PaperRecord>
{
    public void Configure(EntityTypeBuilder<PaperRecord> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.FileName).IsRequired().HasMaxLength(300);
        entity.Property(e => e.SuggestedKindId).HasMaxLength(50);
        entity.Property(e => e.KindId).HasMaxLength(50);
        entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
        entity.Property(e => e.ErrorMessage).HasMaxLength(500);
        // SuggestedEvidenceJson and MaskedModelJson stay TEXT (no max length).
        entity.HasIndex(e => e.KindId);
        entity.HasIndex(e => e.TemplateId);
    }
}
