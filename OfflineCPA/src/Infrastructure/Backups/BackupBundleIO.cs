using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Application.Backups;

namespace Infrastructure.Backups;

/// <summary>
/// Writes one .tbbackup file: plain header, then the entry stream encrypted in
/// fixed-size chunks, through a temporary name, write-through, a flush that
/// reaches the device, then a rename — and verifies the finished file afresh.
/// </summary>
public sealed class BackupBundleWriterImpl : IBackupBundleWriter
{
    public async Task<VerifiedBackup> WriteAndVerifyAsync(
        string folder,
        string fileName,
        IReadOnlyList<BackupEntrySource> entries,
        string schemaId,
        DateTime madeAtUtc,
        string appVersion,
        byte[] vaultSlots,
        byte[] dataKey,
        CancellationToken ct = default)
    {
        var finalPath = Path.Combine(folder, fileName);
        var tmpPath = finalPath + ".tmp";
        var salt = RandomNumberGenerator.GetBytes(BackupFormat.SaltBytes);
        BackupFormat.BuildHeaderPrefixAndJson(
            BackupFormat.CurrentVersion, schemaId, madeAtUtc, appVersion, salt, vaultSlots, out var prefixAndHeader);
        var headerHash = BackupFormat.HeaderHash(prefixAndHeader);
        var key = BackupFormat.DeriveKey(dataKey, salt);

        try
        {
            await using (var output = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
            {
                await output.WriteAsync(prefixAndHeader, ct);

                var state = new ChunkState(output, key, headerHash);
                var entryCount = 0;
                foreach (var entry in entries)
                {
                    if (!BackupEntries.IsAllowed(entry.Name))
                    {
                        throw new BackupException("A file in the data folder is not allowed in a backup. Nothing was written.");
                    }

                    entryCount++;
                    if (entryCount > BackupFormat.MaxEntries)
                    {
                        throw new BackupException("Too many files for one backup. Nothing was written.");
                    }

                    var nameBytes = Encoding.UTF8.GetBytes(entry.Name);
                    await state.WritePlainAsync(BitConverter.GetBytes(nameBytes.Length), ct);
                    await state.WritePlainAsync(nameBytes, ct);
                    var length = new FileInfo(entry.AbsolutePath).Length;
                    await state.WritePlainAsync(BitConverter.GetBytes(length), ct);
                    await using var source = File.OpenRead(entry.AbsolutePath);
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await source.ReadAsync(buffer, ct)) > 0)
                    {
                        await state.WritePlainAsync(buffer.AsMemory(0, read), ct);
                    }
                }

                await state.FinishAsync(ct);
                await output.FlushAsync(ct);
                output.Flush(flushToDisk: true);
            }

            File.Move(tmpPath, finalPath, overwrite: false);
        }
        catch (Exception)
        {
            // A failed write leaves no <name>.tbbackup.tmp behind.
            try
            {
                if (File.Exists(tmpPath))
                {
                    File.Delete(tmpPath);
                }
            }
            catch (IOException)
            {
            }

            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        // Open the finished file afresh and verify every chunk and entry.
        try
        {
            return await BackupBundleReaderImpl.VerifyFileAsync(finalPath, dataKey, ct);
        }
        catch (Exception e) when (e is not BackupException)
        {
            try
            {
                File.Delete(finalPath);
            }
            catch (IOException)
            {
            }

            throw new BackupException(BackupMessages.CheckFailedAfterWrite);
        }
    }

    /// <summary>Buffers plaintext into fixed-size chunks and seals each with a counter nonce.</summary>
    private sealed class ChunkState(Stream output, byte[] key, byte[] headerHash)
    {
        private readonly byte[] _buffer = new byte[BackupFormat.ChunkPlainBytes];
        private int _buffered;
        private long _index;
        private long _totalPlain;

        public async Task WritePlainAsync(ReadOnlyMemory<byte> plain, CancellationToken ct)
        {
            _totalPlain += plain.Length;
            if (_totalPlain > BackupFormat.MaxTotalPlainBytes)
            {
                throw new BackupException("The backup is too large for one file. Nothing was written.");
            }

            var remaining = plain;
            while (remaining.Length > 0)
            {
                var take = Math.Min(remaining.Length, BackupFormat.ChunkPlainBytes - _buffered);
                remaining.Span[..take].CopyTo(_buffer.AsSpan(_buffered));
                _buffered += take;
                remaining = remaining[take..];
                if (_buffered == BackupFormat.ChunkPlainBytes)
                {
                    await FlushChunkAsync(last: false, ct);
                }
            }
        }

        public async Task FinishAsync(CancellationToken ct)
        {
            // The last chunk is always an empty sentinel; pending data goes out as a normal chunk first.
            if (_buffered > 0)
            {
                await FlushChunkAsync(last: false, ct);
            }

            await FlushChunkAsync(last: true, ct);
        }

        private async Task FlushChunkAsync(bool last, CancellationToken ct)
        {
            if (_buffered == 0 && !last)
            {
                return;
            }

            if (_index >= BackupFormat.MaxChunks)
            {
                throw new BackupException("The backup is too large for one file. Nothing was written.");
            }

            var plain = _buffer.AsMemory(0, _buffered);
            var cipher = new byte[_buffered + 16];
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(
                BackupFormat.ChunkNonce(_index),
                plain.Span,
                cipher.AsSpan(16),
                cipher.AsSpan(0, 16),
                BackupFormat.ChunkAad(headerHash, _index, last));

            var record = new byte[4];
            var cipherLength = (uint)cipher.Length;
            BinaryPrimitives.WriteUInt32LittleEndian(record, cipherLength | (last ? 0x8000_0000u : 0u));
            await output.WriteAsync(record, ct);
            await output.WriteAsync(cipher, ct);

            _index++;
            _buffered = 0;
        }
    }
}

/// <summary>
/// Reads a .tbbackup file: header first, then every chunk verified against the
/// whole-header hash, the chunk index and the last-chunk flag. Verification reads
/// the whole file before anything is extracted; extraction is a second pass that
/// writes only allowed entry names into the staging folder.
/// </summary>
public sealed class BackupBundleReaderImpl : IBackupBundleReader
{
    public async Task<BackupHeader> ReadHeaderAsync(string path, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(path);
        var (header, _) = await ReadHeaderAsync(stream, ct);
        return header;
    }

    public Task<VerifiedBackup> VerifyAsync(string path, byte[] dataKey, CancellationToken ct = default) =>
        VerifyFileAsync(path, dataKey, ct);

    public async Task ExtractToAsync(string path, byte[] dataKey, string stagingDir, CancellationToken ct = default)
    {
        Directory.CreateDirectory(stagingDir);
        await using var stream = File.OpenRead(path);
        await VerifyStreamAsync(stream, dataKey, stagingDir, ct);
    }

    internal static async Task<VerifiedBackup> VerifyFileAsync(string path, byte[] dataKey, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return await VerifyStreamAsync(stream, dataKey, extractDir: null, ct);
    }

    private static async Task<(BackupHeader Header, byte[] PrefixAndHeader)> ReadHeaderAsync(Stream stream, CancellationToken ct)
    {
        var prefix = new byte[10];
        await ReadExactlyAsync(stream, prefix, ct);
        var declared = BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(6));
        if (declared is 0 or > 1_000_000)
        {
            throw new BackupFormatException(BackupFormatErrorKind.Damaged, "bad header length");
        }

        var rest = new byte[declared];
        await ReadExactlyAsync(stream, rest, ct);
        var (header, prefixAndHeader) = BackupFormat.ParseHeader(prefix.Concat(rest).ToArray());
        return (header, prefixAndHeader);
    }

    private static async Task<VerifiedBackup> VerifyStreamAsync(Stream stream, byte[] dataKey, string? extractDir, CancellationToken ct)
    {
        var (header, prefixAndHeader) = await ReadHeaderAsync(stream, ct);
        var headerHash = BackupFormat.HeaderHash(prefixAndHeader);
        var key = BackupFormat.DeriveKey(dataKey, header.HkdfSalt);
        try
        {
            var entries = new List<VerifiedEntry>();
            long totalPlain = 0;
            var parser = new EntryParser(extractDir);
            long index = 0;
            while (true)
            {
                var lengthBytes = new byte[4];
                var read = await stream.ReadAsync(lengthBytes, ct);
                if (read == 0)
                {
                    throw new BackupFormatException(BackupFormatErrorKind.Damaged, "missing last chunk");
                }

                if (read < 4)
                {
                    throw new BackupFormatException(BackupFormatErrorKind.Damaged, "truncated chunk header");
                }

                if (index >= BackupFormat.MaxChunks)
                {
                    throw new BackupFormatException(BackupFormatErrorKind.Damaged, "too many chunks");
                }

                var raw = BinaryPrimitives.ReadUInt32LittleEndian(lengthBytes);
                var last = (raw & 0x8000_0000u) != 0;
                var cipherLength = (int)(raw & 0x7fff_ffffu);
                if (cipherLength < 16 || cipherLength > BackupFormat.ChunkPlainBytes + 16)
                {
                    throw new BackupFormatException(BackupFormatErrorKind.Damaged, "bad chunk length");
                }

                var cipher = new byte[cipherLength];
                await ReadExactlyAsync(stream, cipher, ct);
                var plain = new byte[cipherLength - 16];
                using var aes = new AesGcm(key, 16);
                try
                {
                    aes.Decrypt(
                        BackupFormat.ChunkNonce(index),
                        cipher.AsSpan(16),
                        cipher.AsSpan(0, 16),
                        plain,
                        BackupFormat.ChunkAad(headerHash, index, last));
                }
                catch (CryptographicException)
                {
                    throw new BackupFormatException(BackupFormatErrorKind.Damaged, "chunk authentication failed");
                }

                totalPlain += plain.Length;
                if (totalPlain > BackupFormat.MaxTotalPlainBytes)
                {
                    throw new BackupFormatException(BackupFormatErrorKind.Damaged, "too large");
                }

                if (last)
                {
                    if (plain.Length != 0)
                    {
                        throw new BackupFormatException(BackupFormatErrorKind.Damaged, "last chunk not empty");
                    }

                    if (stream.Position != stream.Length)
                    {
                        throw new BackupFormatException(BackupFormatErrorKind.Damaged, "bytes appended after the last chunk");
                    }

                    break;
                }

                await parser.FeedAsync(plain, entries, ct);
                index++;
            }

            parser.Finish(entries);
            return new VerifiedBackup(header, entries, totalPlain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static async Task ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken ct)
    {
        while (buffer.Length > 0)
        {
            var read = await stream.ReadAsync(buffer, ct);
            if (read == 0)
            {
                throw new BackupFormatException(BackupFormatErrorKind.Damaged, "unexpected end of file");
            }

            buffer = buffer[read..];
        }
    }

    /// <summary>Parses the entry framing (u32 name length, name, u64 content length, content) out of the decrypted stream.</summary>
    private sealed class EntryParser(string? extractDir)
    {
        private readonly MemoryStream _pending = new();
        private string? _currentName;
        private long _currentRemaining;
        private FileStream? _currentFile;

        public async Task FeedAsync(byte[] plain, List<VerifiedEntry> entries, CancellationToken ct)
        {
            _pending.Write(plain, 0, plain.Length);
            var data = _pending.GetBuffer();
            var length = (int)_pending.Length;
            var position = 0;
            while (true)
            {
                if (_currentName is null)
                {
                    if (length - position < 4) break;
                    var nameLength = BitConverter.ToInt32(data, position);
                    if (nameLength is < 1 or > 300) throw new BackupFormatException(BackupFormatErrorKind.Damaged, "bad entry name length");
                    if (length - position - 4 < nameLength + 8) break;
                    var name = Encoding.UTF8.GetString(data, position + 4, nameLength);
                    if (!BackupEntries.IsAllowed(name))
                    {
                        throw new BackupFormatException(BackupFormatErrorKind.Damaged, "entry name not allowed");
                    }

                    _currentName = name;
                    _currentRemaining = BitConverter.ToInt64(data, position + 4 + nameLength);
                    if (_currentRemaining < 0 || _currentRemaining > BackupFormat.MaxTotalPlainBytes)
                    {
                        throw new BackupFormatException(BackupFormatErrorKind.Damaged, "bad entry length");
                    }

                    if (entries.Count >= BackupFormat.MaxEntries)
                    {
                        throw new BackupFormatException(BackupFormatErrorKind.Damaged, "too many entries");
                    }

                    entries.Add(new VerifiedEntry(name, _currentRemaining));
                    position += 4 + nameLength + 8;
                    if (extractDir is not null)
                    {
                        var target = SafeTargetPath(extractDir, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        _currentFile = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough);
                    }

                    if (_currentRemaining == 0)
                    {
                        _currentFile?.Dispose();
                        _currentFile = null;
                        _currentName = null;
                    }
                }

                var available = length - position;
                if (available <= 0) break;
                var take = (int)Math.Min(available, _currentRemaining);
                if (extractDir is not null && _currentFile is not null)
                {
                    await _currentFile.WriteAsync(data.AsMemory(position, take), ct);
                }

                _currentRemaining -= take;
                position += take;
                if (_currentRemaining == 0)
                {
                    _currentFile?.Dispose();
                    _currentFile = null;
                    _currentName = null;
                }
            }

            // Keep the unconsumed tail.
            var tail = data.AsMemory(position, length - position);
            _pending.SetLength(0);
            await _pending.WriteAsync(tail, ct);
        }

        public void Finish(List<VerifiedEntry> entries)
        {
            if (_currentName is not null || _pending.Length > 0)
            {
                throw new BackupFormatException(BackupFormatErrorKind.Damaged, "truncated entry");
            }
        }

        private static string SafeTargetPath(string stagingDir, string name)
        {
            var root = Path.GetFullPath(stagingDir);
            var target = Path.GetFullPath(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new BackupFormatException(BackupFormatErrorKind.Damaged, "entry escapes the staging folder");
            }

            return target;
        }
    }
}
