using System.Text.Json;
using Application.Backups;

namespace Infrastructure.Backups;

/// <summary>
/// The small local index of backup files this app made and checked: full path to
/// entries-up-to, documents, last check time and damaged flag. Kept in one JSON
/// file under the data folder; it is never a log and never leaves the machine.
/// </summary>
public sealed class BackupIndexStore(IBackupPaths paths) : IBackupIndexStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, BackupIndexEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    private sealed record IndexFile(Dictionary<string, BackupIndexEntry>? Files);

    public async Task<IReadOnlyDictionary<string, BackupIndexEntry>> LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            return _entries;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task RecordCheckedAsync(string fullPath, int entriesUpTo, int documents, DateTime checkedAtUtc, CancellationToken ct = default) =>
        RecordAsync(fullPath, new BackupIndexEntry(entriesUpTo, documents, checkedAtUtc, Damaged: false), ct);

    public Task RecordDamagedAsync(string fullPath, CancellationToken ct = default) =>
        RecordAsync(fullPath, new BackupIndexEntry(0, 0, DateTime.UtcNow, Damaged: true), ct);

    private async Task EnsureLoadedAsync(CancellationToken ct)
    {
        if (_loaded)
        {
            return;
        }

        if (File.Exists(paths.BackupIndexFile))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<IndexFile>(await File.ReadAllTextAsync(paths.BackupIndexFile, ct));
                _entries = parsed?.Files ?? new Dictionary<string, BackupIndexEntry>(StringComparer.OrdinalIgnoreCase);
            }
            catch (JsonException)
            {
                _entries = new Dictionary<string, BackupIndexEntry>(StringComparer.OrdinalIgnoreCase);
            }
        }

        _loaded = true;
    }

    private async Task RecordAsync(string fullPath, BackupIndexEntry entry, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await EnsureLoadedAsync(ct);
            _entries[Path.GetFullPath(fullPath)] = entry;
            var tmp = paths.BackupIndexFile + ".tmp";
            await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(new IndexFile(_entries)), ct);
            File.Move(tmp, paths.BackupIndexFile, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }
}
