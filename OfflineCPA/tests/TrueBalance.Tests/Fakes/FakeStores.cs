using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace TrueBalance.Tests.Fakes;

/// <summary>Minimal in-memory import store for pipeline tests: batches and staged rows.</summary>
public sealed class FakeImportStore : IImportStore
{
    public List<ImportBatch> Batches { get; } = new();
    public List<StagedRow> Rows { get; } = new();
    public Guid BankAccount { get; set; } = Guid.NewGuid();

    public Task AddBatchAsync(ImportBatch batch, CancellationToken ct = default) { Batches.Add(batch); return Task.CompletedTask; }
    public Task<ImportBatch?> FindBatchAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(Batches.FirstOrDefault(b => b.Id == id));
    public Task<IReadOnlyList<ImportBatch>> GetBatchesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<ImportBatch>>(Batches.ToList());
    public Task AddRowsAsync(IEnumerable<StagedRow> rows, CancellationToken ct = default) { Rows.AddRange(rows); return Task.CompletedTask; }
    public Task<StagedRow?> FindRowAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(Rows.FirstOrDefault(r => r.Id == id));
    public Task<IReadOnlyList<StagedRow>> GetRowsAsync(Guid batchId, CancellationToken ct = default, bool includeDiscarded = false)
        => Task.FromResult<IReadOnlyList<StagedRow>>(Rows.Where(r => r.BatchId == batchId && (includeDiscarded || r.Status != StagedRowStatus.Discarded)).ToList());
    public Task<IReadOnlyList<StagedRow>> GetAccountRowsAsync(Guid bankAccountId, DateOnly from, DateOnly to, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<StagedRow>>(Rows.Where(r => r.BankAccountId == bankAccountId && r.Date >= from && r.Date <= to).ToList());
    public Task<Guid?> LastPostedCategoryAsync(string matchKey, CancellationToken ct = default)
        => Task.FromResult<Guid?>(Rows.Where(r => r.MatchKey == matchKey && r.Status == StagedRowStatus.Posted).OrderByDescending(r => r.PostedAtUtc).Select(r => r.CategoryAccountId).FirstOrDefault());
    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(accountId == BankAccount);
    public Task<AccountType?> FindAccountTypeAsync(Guid accountId, CancellationToken ct = default)
        => Task.FromResult(accountId == BankAccount ? AccountType.Asset : (AccountType?)null);
    public Task<CsvMappingProfile?> FindProfileAsync(string bankName, Domain.Enums.PaperFormat format = Domain.Enums.PaperFormat.Csv, CancellationToken ct = default) => Task.FromResult<CsvMappingProfile?>(null);
    public Task AddProfileAsync(CsvMappingProfile profile, CancellationToken ct = default) => Task.CompletedTask;
    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class FakeMileageLogStore : IMileageLogStore
{
    public List<MileageLogEntry> Entries { get; } = new();

    public Task AddAsync(MileageLogEntry entry, CancellationToken cancellationToken = default)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MileageLogEntry>> ListAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<MileageLogEntry>>(Entries.OrderBy(e => e.Date).ToList());

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Entries.RemoveAll(e => e.Id == id);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class FakeExpenseStore : IExpenseStore
{
    public List<ExpenseRecord> Records { get; } = new();

    public Task AddAsync(ExpenseRecord expense, CancellationToken ct = default)
    {
        Records.Add(expense);
        return Task.CompletedTask;
    }

    public Task<ExpenseRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(Records.FirstOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<ExpenseRecord>> ListAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<ExpenseRecord>>(Records.OrderBy(e => e.Date).ToList());

    public void Remove(ExpenseRecord expense) => Records.Remove(expense);

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>In-memory book settings: one row with a fixed chart and tax year, or none when Book is set to null.</summary>
public sealed class FakeBookSettingsStore : IBookSettingsStore
{
    public FakeBookSettingsStore(int taxYear = 2026) =>
        Book = new BookSettings { Chart = "s-corporation", TaxYear = taxYear };

    public BookSettings? Book { get; set; }

    public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Book);
}

/// <summary>Minimal in-memory paper inbox for report and year-close tests.</summary>
public sealed class FakePaperStore : Application.Papers.Ports.IPaperStore
{
    public List<PaperRecord> Papers { get; } = new();

    public Task AddAsync(PaperRecord paper, CancellationToken ct = default)
    {
        Papers.Add(paper);
        return Task.CompletedTask;
    }

    public Task<PaperRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(Papers.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<PaperRecord>> ListAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<PaperRecord>>(Papers.ToList());

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}
