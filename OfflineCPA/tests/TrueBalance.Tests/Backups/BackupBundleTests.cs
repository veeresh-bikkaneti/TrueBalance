using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Application.Backups;
using Infrastructure.Backups;
using Xunit;

namespace TrueBalance.Tests.Backups;

/// <summary>
/// The .tbbackup bundle format: round trip, every tamper case, key separation and
/// the entry allow list. All fake content; no real names or numbers.
/// </summary>
public class BackupBundleTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tb-bundle-").FullName;
    private readonly byte[] _dataKey = RandomNumberGenerator.GetBytes(32);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static readonly byte[] VaultSlots = Encoding.UTF8.GetBytes("""{"Version":2,"Kdf":"PBKDF2-HMAC-SHA256","Iterations":600000}""");

    private string WriteBundle(string fileName, IReadOnlyList<BackupEntrySource> entries, byte[]? dataKey = null, string schemaId = "20261203190404_BackupSettings", ushort version = BackupFormat.CurrentVersion, byte[]? saltOverride = null, byte[]? slotsOverride = null)
    {
        dataKey ??= _dataKey;
        var path = Path.Combine(_root, fileName);
        // Write through the real writer for the happy path; the tamper cases below rewrite bytes directly.
        var writer = new BackupBundleWriterImpl();
        writer.WriteAndVerifyAsync(_root, fileName, entries, schemaId, new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc),
            "2.0.0-test", slotsOverride ?? VaultSlots, dataKey).GetAwaiter().GetResult();
        return path;
    }

    private IReadOnlyList<BackupEntrySource> SampleEntries() => new List<BackupEntrySource>
    {
        new(BackupEntries.Database, WriteTemp("db.bin", RandomNumberGenerator.GetBytes(5000))),
        new(BackupEntries.BooksKeySeal, WriteTemp("key.vault", RandomNumberGenerator.GetBytes(64))),
        new(BackupEntries.FingerprintKey, WriteTemp("fp.key", RandomNumberGenerator.GetBytes(32))),
        new(BackupEntries.VaultSettings, WriteTemp("vault.json", VaultSlots)),
        new("user-assets/" + Guid.NewGuid().ToString("N") + ".pdf.enc", WriteTemp("doc.enc", RandomNumberGenerator.GetBytes(100_000))),
    };

    private string WriteTemp(string name, byte[] content)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public async Task Round_trip_verifies_and_extracts_identical_bytes()
    {
        var entries = SampleEntries();
        var path = WriteBundle("b.tbbackup", entries);

        var reader = new BackupBundleReaderImpl();
        var verified = await reader.VerifyAsync(path, _dataKey);
        Assert.Equal(5, verified.Entries.Count);
        Assert.Equal(BackupFormat.CurrentVersion, verified.Header.Version);
        Assert.Equal("20261203190404_BackupSettings", verified.Header.SchemaId);

        var staging = Path.Combine(_root, "staging");
        await reader.ExtractToAsync(path, _dataKey, staging);
        foreach (var entry in entries)
        {
            var extracted = Path.Combine(staging, entry.Name.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(extracted), entry.Name);
            Assert.Equal(await File.ReadAllBytesAsync(entry.AbsolutePath), await File.ReadAllBytesAsync(extracted));
        }
    }

    [Fact]
    public async Task Two_backups_of_the_same_books_use_different_keys()
    {
        var entries = SampleEntries();
        var a = WriteBundle("a.tbbackup", entries);
        var b = WriteBundle("b.tbbackup", entries);
        var reader = new BackupBundleReaderImpl();
        var headerA = await reader.ReadHeaderAsync(a);
        var headerB = await reader.ReadHeaderAsync(b);
        Assert.NotEqual(headerA.HkdfSalt, headerB.HkdfSalt);
        Assert.NotEqual(BackupFormat.DeriveKey(_dataKey, headerA.HkdfSalt), BackupFormat.DeriveKey(_dataKey, headerB.HkdfSalt));
        // And A does not open under B's salt-derived key.
        await Assert.ThrowsAsync<BackupFormatException>(() => reader.VerifyAsync(a, BackupFormat.DeriveKey(_dataKey, headerB.HkdfSalt)));
    }

    [Fact]
    public async Task Flipping_one_byte_anywhere_fails_and_extracts_nothing()
    {
        var path = WriteBundle("t.tbbackup", SampleEntries());
        var bytes = await File.ReadAllBytesAsync(path);
        bytes[bytes.Length / 2] ^= 0x01;
        await File.WriteAllBytesAsync(path, bytes);
        var reader = new BackupBundleReaderImpl();
        var ex = await Assert.ThrowsAsync<BackupFormatException>(() => reader.VerifyAsync(path, _dataKey));
        Assert.Equal(BackupFormatErrorKind.Damaged, ex.Kind);
    }

    [Fact]
    public async Task Cutting_the_last_chunk_fails()
    {
        var path = WriteBundle("t.tbbackup", SampleEntries());
        var bytes = await File.ReadAllBytesAsync(path);
        await File.WriteAllBytesAsync(path, bytes[..^20]);
        await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().VerifyAsync(path, _dataKey));
    }

    [Fact]
    public async Task Swapping_two_chunks_fails()
    {
        // Over 2 MiB of content so the first two chunks are both full-size and can swap bodies in place.
        var entries = new List<BackupEntrySource>
        {
            new(BackupEntries.Database, WriteTemp("big.bin", RandomNumberGenerator.GetBytes(2 * 1024 * 1024 + 123))),
        };
        var path = WriteBundle("t.tbbackup", entries);
        var bytes = await File.ReadAllBytesAsync(path);
        // Header is 10 + json; find the first chunk record and the second, swap their ciphertexts.
        var headerLen = 10 + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(6));
        var firstLen = (int)(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(headerLen)) & 0x7fff_ffff);
        var firstStart = headerLen + 4;
        var secondStart = firstStart + firstLen;
        var secondLen = (int)(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(secondStart)) & 0x7fff_ffff);
        Assert.Equal(firstLen, secondLen); // both full chunks, so the swap keeps the length prefixes valid
        var firstCipher = bytes.AsSpan(firstStart, firstLen).ToArray();
        var secondCipher = bytes.AsSpan(secondStart + 4, secondLen).ToArray();
        // Swap the two ciphertext bodies, keeping the length prefixes in place.
        firstCipher.CopyTo(bytes.AsSpan(secondStart + 4));
        secondCipher.CopyTo(bytes.AsSpan(firstStart));
        await File.WriteAllBytesAsync(path, bytes);
        await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().VerifyAsync(path, _dataKey));
    }

    [Fact]
    public async Task Appending_bytes_fails()
    {
        var path = WriteBundle("t.tbbackup", SampleEntries());
        await using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write))
        {
            await stream.WriteAsync(new byte[] { 1, 2, 3 });
        }

        await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().VerifyAsync(path, _dataKey));
    }

    [Fact]
    public async Task Changing_the_header_fails_even_with_the_right_key()
    {
        var path = WriteBundle("t.tbbackup", SampleEntries());
        var bytes = await File.ReadAllBytesAsync(path);
        var headerLen = 10 + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(6));
        bytes[headerLen - 2] ^= 0x01; // inside the header json
        await File.WriteAllBytesAsync(path, bytes);
        await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().VerifyAsync(path, _dataKey));
    }

    [Fact]
    public async Task A_header_with_its_salt_changed_fails()
    {
        var path = WriteBundle("t.tbbackup", SampleEntries());
        var bytes = (await File.ReadAllBytesAsync(path)).ToList();
        // The salt lives in the header json; flip one base64 char of it.
        var json = Encoding.UTF8.GetString(bytes.ToArray().AsSpan(10, (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.ToArray().AsSpan(6))));
        var saltAt = json.IndexOf("\"HkdfSalt\":\"", StringComparison.Ordinal) + 12;
        bytes[10 + saltAt] = bytes[10 + saltAt] == (byte)'A' ? (byte)'B' : (byte)'A';
        await File.WriteAllBytesAsync(path, bytes.ToArray());
        await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().VerifyAsync(path, _dataKey));
    }

    [Fact]
    public async Task A_newer_format_version_is_refused_with_its_kind()
    {
        var path = WriteBundle("t.tbbackup", SampleEntries());
        var bytes = await File.ReadAllBytesAsync(path);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)2); // outer version
        await File.WriteAllBytesAsync(path, bytes);
        var ex = await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().ReadHeaderAsync(path));
        Assert.Equal(BackupFormatErrorKind.NewerVersion, ex.Kind);
    }

    [Fact]
    public async Task Swapping_the_slot_block_for_another_backups_fails_with_the_right_key()
    {
        var otherSlots = Encoding.UTF8.GetBytes("""{"Version":2,"Kdf":"PBKDF2-HMAC-SHA256","Iterations":600000,"Passphrase":{"Salt":"AAAA","SealedKey":"BBBB"}}""");
        var path = WriteBundle("t.tbbackup", SampleEntries(), slotsOverride: otherSlots);
        // The file was written with otherSlots consistently, so verify passes; now swap slots in the header only.
        var bytes = (await File.ReadAllBytesAsync(path)).ToList();
        var json = Encoding.UTF8.GetString(bytes.ToArray().AsSpan(10, (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.ToArray().AsSpan(6))));
        var slotsAt = json.IndexOf("\"VaultSlots\":\"", StringComparison.Ordinal) + 14;
        bytes[10 + slotsAt] = bytes[10 + slotsAt] == (byte)'A' ? (byte)'B' : (byte)'A';
        await File.WriteAllBytesAsync(path, bytes.ToArray());
        // The header hash changed, so every chunk must fail even though the passphrase is right.
        await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().VerifyAsync(path, _dataKey));
    }

    [Fact]
    public async Task The_writer_refuses_entry_names_outside_the_allowed_list()
    {
        var writer = new BackupBundleWriterImpl();
        var bad = new List<BackupEntrySource>
        {
            new("../evil.txt", WriteTemp("evil.txt", new byte[] { 1 })),
        };
        await Assert.ThrowsAsync<BackupException>(() => writer.WriteAndVerifyAsync(
            _root, "bad.tbbackup", bad, "s", DateTime.UtcNow, "t", VaultSlots, _dataKey));

        var absolute = new List<BackupEntrySource> { new(Path.Combine(_root, "abs.txt"), WriteTemp("abs.txt", new byte[] { 1 })) };
        await Assert.ThrowsAsync<BackupException>(() => writer.WriteAndVerifyAsync(
            _root, "bad2.tbbackup", absolute, "s", DateTime.UtcNow, "t", VaultSlots, _dataKey));

        var outside = new List<BackupEntrySource> { new("logs/app.log", WriteTemp("app.log", new byte[] { 1 })) };
        await Assert.ThrowsAsync<BackupException>(() => writer.WriteAndVerifyAsync(
            _root, "bad3.tbbackup", outside, "s", DateTime.UtcNow, "t", VaultSlots, _dataKey));
    }

    [Fact]
    public async Task A_crafted_bundle_with_a_disallowed_entry_name_is_refused_on_verify()
    {
        // Build a well-formed bundle by hand whose single entry name is "../evil".
        var path = Path.Combine(_root, "crafted.tbbackup");
        var salt = RandomNumberGenerator.GetBytes(BackupFormat.SaltBytes);
        BackupFormat.BuildHeaderPrefixAndJson(1, "s", DateTime.UtcNow, "t", salt, VaultSlots, out var prefixAndHeader);
        var headerHash = BackupFormat.HeaderHash(prefixAndHeader);
        var key = BackupFormat.DeriveKey(_dataKey, salt);
        var name = Encoding.UTF8.GetBytes("../evil");
        var content = Encoding.UTF8.GetBytes("x");
        using var plain = new MemoryStream();
        plain.Write(BitConverter.GetBytes(name.Length));
        plain.Write(name);
        plain.Write(BitConverter.GetBytes((long)content.Length));
        plain.Write(content);
        var plainBytes = plain.ToArray();

        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            await output.WriteAsync(prefixAndHeader);
            var cipher = new byte[plainBytes.Length + 16];
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(BackupFormat.ChunkNonce(0), plainBytes, cipher.AsSpan(16), cipher.AsSpan(0, 16), BackupFormat.ChunkAad(headerHash, 0, last: false));
            var len = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(len, (uint)cipher.Length);
            await output.WriteAsync(len);
            await output.WriteAsync(cipher);
            var marker = new byte[16];
            using var aes2 = new AesGcm(key, 16);
            aes2.Encrypt(BackupFormat.ChunkNonce(1), ReadOnlySpan<byte>.Empty, Array.Empty<byte>(), marker, BackupFormat.ChunkAad(headerHash, 1, last: true));
            BinaryPrimitives.WriteUInt32LittleEndian(len, 16 | 0x8000_0000u);
            await output.WriteAsync(len);
            await output.WriteAsync(marker);
        }

        var ex = await Assert.ThrowsAsync<BackupFormatException>(() => new BackupBundleReaderImpl().VerifyAsync(path, _dataKey));
        Assert.Equal(BackupFormatErrorKind.Damaged, ex.Kind);
    }
}
