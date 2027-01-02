using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Infrastructure.Data;

public class OfflineCPADbContext : DbContext
{
    public OfflineCPADbContext(DbContextOptions<OfflineCPADbContext> options) : base(options)
    {
    }

    public DbSet<Account> Accounts { get; set; } = null!;
    public DbSet<Transaction> Transactions { get; set; } = null!;
    public DbSet<JournalEntry> JournalEntries { get; set; } = null!;
    public DbSet<Period> Periods { get; set; } = null!;
    public DbSet<Posting> Postings { get; set; } = null!;
    public DbSet<LedgerAuditRecord> LedgerAuditRecords { get; set; } = null!;
    public DbSet<ImportBatch> ImportBatches { get; set; } = null!;
    public DbSet<StagedRow> StagedRows { get; set; } = null!;
    public DbSet<BookSettings> BookSettings { get; set; } = null!;
    public DbSet<MileageLogEntry> MileageLog { get; set; } = null!;
    public DbSet<VehicleAnswers> VehicleAnswers { get; set; } = null!;
    public DbSet<CostOfGoodsAnswers> CostOfGoodsAnswers { get; set; } = null!;
    public DbSet<ExpenseRecord> Expenses { get; set; } = null!;
    public DbSet<Vendor> Vendors { get; set; } = null!;
    public DbSet<BookLink> BookLinks { get; set; } = null!;
    public DbSet<VendorPayment> VendorPayments { get; set; } = null!;
    public DbSet<PaperTemplate> PaperTemplates { get; set; } = null!;
    public DbSet<PaperRecord> PaperRecords { get; set; } = null!;
    public DbSet<PayrollRecord> PayrollRecords { get; set; } = null!;
    public DbSet<PayrollTaxPayment> PayrollTaxPayments { get; set; } = null!;
    public DbSet<CategoryRule> CategoryRules { get; set; } = null!;
    public DbSet<RecurringEntry> RecurringEntries { get; set; } = null!;
    public DbSet<RecurringOccurrence> RecurringOccurrences { get; set; } = null!;
    public DbSet<Shareholder> Shareholders { get; set; } = null!;
    public DbSet<TaxPayment> TaxPayments { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new ImportBatchConfiguration());
        modelBuilder.ApplyConfiguration(new StagedRowConfiguration());
        modelBuilder.ApplyConfiguration(new PaperTemplateConfiguration());
        modelBuilder.ApplyConfiguration(new PaperRecordConfiguration());
        modelBuilder.ApplyConfiguration(new ExpenseRecordConfiguration());
        modelBuilder.ApplyConfiguration(new PayrollRecordConfiguration());
        modelBuilder.ApplyConfiguration(new PayrollTaxPaymentConfiguration());

        modelBuilder.Entity<Account>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(150);
            entity.Property(e => e.Code).IsRequired().HasMaxLength(50);
            entity.HasIndex(e => e.Code).IsUnique();
            entity.Property(e => e.TaxLineId).HasMaxLength(20);
        });

        modelBuilder.Entity<BookSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Chart).IsRequired().HasMaxLength(50);
            entity.Property(e => e.BackupFolder).HasMaxLength(1000);
            entity.Property(e => e.BackupTipDismissedForFolder).HasMaxLength(1000);
            entity.Property(e => e.AccountingBasis).HasMaxLength(10).HasDefaultValue("cash");
        });

        modelBuilder.Entity<ImportBatch>().Property(b => b.FileName).HasMaxLength(260);

        modelBuilder.Entity<VehicleAnswers>(entity =>
        {
            entity.HasKey(e => e.TaxYear);
            entity.Property(e => e.TaxYear).ValueGeneratedNever();
        });

        modelBuilder.Entity<CostOfGoodsAnswers>(entity =>
        {
            entity.HasKey(e => e.TaxYear);
            entity.Property(e => e.TaxYear).ValueGeneratedNever();
            entity.Property(e => e.OpeningInventory).HasColumnType("numeric(18,2)");
            entity.Property(e => e.Labor).HasColumnType("numeric(18,2)");
            entity.Property(e => e.Materials).HasColumnType("numeric(18,2)");
            entity.Property(e => e.OtherCosts).HasColumnType("numeric(18,2)");
            entity.Property(e => e.ClosingInventory).HasColumnType("numeric(18,2)");
        });

        modelBuilder.Entity<MileageLogEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Purpose).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Miles).HasColumnType("numeric(10,1)");
            entity.Property(e => e.StartOdometer).HasColumnType("numeric(10,1)");
            entity.Property(e => e.EndOdometer).HasColumnType("numeric(10,1)");
            entity.Property(e => e.Destination).HasMaxLength(500);
            entity.Property(e => e.StartingPoint).HasMaxLength(500);
            entity.Property(e => e.Vehicle).HasMaxLength(200);
            entity.HasIndex(e => e.Date);
            entity.HasIndex(e => e.SourcePaperId);
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Description).IsRequired().HasMaxLength(500);
        });

        modelBuilder.Entity<Period>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.LockedAtUtc);
            entity.Ignore(e => e.DomainEvents);
        });

        modelBuilder.Entity<JournalEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Memo).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Reference).HasMaxLength(100);

            entity.HasOne<Period>()
                .WithMany()
                .HasForeignKey(e => e.PeriodId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(e => e.Postings)
                .WithOne()
                .HasForeignKey(p => p.JournalEntryId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Metadata.FindNavigation(nameof(JournalEntry.Postings))!
                .SetPropertyAccessMode(PropertyAccessMode.Field);

            entity.HasIndex(e => e.PeriodId);
            entity.HasIndex(e => e.Status);
            entity.Ignore(e => e.DomainEvents);
        });

        modelBuilder.Entity<Posting>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Amount).HasColumnType("numeric(18,2)");
            entity.Property(e => e.Memo).HasMaxLength(500);

            entity.HasOne(p => p.Account)
                .WithMany(a => a.Postings)
                .HasForeignKey(p => p.AccountId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(e => e.AccountId);
        });

        modelBuilder.Entity<LedgerAuditRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.LocalUserId).IsRequired().HasMaxLength(100);
            entity.Property(e => e.EventType).IsRequired().HasMaxLength(40);
            entity.Property(e => e.Details).IsRequired().HasMaxLength(500);
        });

        modelBuilder.Entity<Vendor>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(400);
            entity.Property(e => e.TaxIdKind).HasMaxLength(8);
            entity.Property(e => e.TaxIdLastFour).HasMaxLength(4);
        });

        modelBuilder.Entity<BookLink>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Source).IsRequired().HasMaxLength(30);
            entity.Property(e => e.Role).HasConversion<string>().HasMaxLength(10);
            entity.HasIndex(e => new { e.EntryId, e.Role }).IsUnique();
            entity.HasIndex(e => new { e.Source, e.SourceId }).IsUnique();
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(l => l.EntryId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<VendorPayment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.VendorId);
            entity.HasIndex(e => e.LedgerEntryId).IsUnique();
            entity.Property(e => e.PaidBy).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.LinkedAtUtc).IsRequired();
            // A link always points at a real vendor and a real entry; neither can be deleted while linked.
            entity.HasOne<Vendor>().WithMany().HasForeignKey(p => p.VendorId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(p => p.LedgerEntryId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CategoryRule>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PayeeContains).IsRequired().HasMaxLength(CategoryRule.MaxPayeeLength);
            entity.HasIndex(e => new { e.Learned, e.SortOrder });
        });

        modelBuilder.Entity<RecurringEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Payee).IsRequired().HasMaxLength(RecurringEntry.MaxPayeeLength);
            entity.Property(e => e.Amount).HasColumnType("numeric(18,2)");
            entity.Property(e => e.Frequency).HasConversion<string>().HasMaxLength(16);
        });

        modelBuilder.Entity<RecurringOccurrence>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PeriodKey).IsRequired().HasMaxLength(16);
            entity.Property(e => e.State).IsRequired().HasMaxLength(16);
            entity.HasIndex(e => new { e.RecurringEntryId, e.PeriodKey }).IsUnique();
            entity.HasOne<RecurringEntry>().WithMany().HasForeignKey(o => o.RecurringEntryId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Shareholder>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(400);
        });

        modelBuilder.Entity<TaxPayment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TaxYear);
            entity.Property(e => e.Who).IsRequired().HasMaxLength(12);
            entity.Property(e => e.Type).IsRequired().HasMaxLength(12);
            entity.Property(e => e.StateName).HasMaxLength(60);
            entity.Property(e => e.Amount).HasColumnType("numeric(18,2)");
            entity.Property(e => e.Confirmation).HasMaxLength(100);
            entity.Property(e => e.DifferentFromLineIds).HasMaxLength(400);
            entity.HasOne<Shareholder>().WithMany().HasForeignKey(t => t.ShareholderId).OnDelete(DeleteBehavior.Restrict);
        });
        // W17 / BG-390: SQLite hands *Utc values back as DateTimeKind.Unspecified, so the API sent them
        // without a "Z" and the browser read them as local time. Mark them UTC on read; writes are unchanged.
        var utcOnRead = new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        var nullableUtcOnRead = new ValueConverter<DateTime?, DateTime?>(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (!property.Name.EndsWith("Utc", StringComparison.Ordinal)) continue;
                if (property.ClrType == typeof(DateTime)) property.SetValueConverter(utcOnRead);
                else if (property.ClrType == typeof(DateTime?)) property.SetValueConverter(nullableUtcOnRead);
            }
        }
    }
}
