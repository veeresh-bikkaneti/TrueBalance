using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Backups;

namespace Infrastructure.Backups;

/// <summary>
/// The .tbbackup bundle format, version 1. A small plain header, then fixed-size
/// AES-256-GCM chunks. The per-backup key is HKDF-SHA256 over the vault's data key
/// with a fresh random salt per backup (its own info string), so no two backups
/// share a key. Every chunk's nonce is a 12-byte big-endian counter and its
/// associated data carries the whole-header hash, the chunk index and a last-chunk
/// flag, so a reordered, cut or appended file fails.
/// [High 2/2: AesGcm supports only 96-bit (12-byte) nonces and 12-16 byte tags on
/// Windows/Linux, and NIST SP 800-38D caps invocations per key at 2^32 for 96-bit
/// nonces — learn.microsoft.com/dotnet/api/system.security.cryptography.aesgcm and
/// /dotnet/standard/security/cross-platform-cryptography; HKDF.DeriveKey performs
/// RFC 5869 extract-and-expand — learn.microsoft.com/dotnet/api/system.security.cryptography.hkdf.
/// The chunk cap below (2^24) stays well under 2^32.]
/// </summary>
public static class BackupFormat
{
    public const string Magic = "TBBK";
    public const ushort CurrentVersion = 1;
    public const int ChunkPlainBytes = 1024 * 1024;
    public const long MaxChunks = 1L << 24; // well below the 2^32 AesGcm invocation limit
    public const int MaxEntries = 100_000;
    public const long MaxTotalPlainBytes = 64L << 30; // 64 GiB cap on one backup file
    public const int SaltBytes = 32;
    public static readonly byte[] HkdfInfo = "TrueBalance backup v1"u8.ToArray();

    private const int HeaderPrefixBytes = 4 + 2 + 4; // magic + version + header length

    public sealed record HeaderJson(
        string Magic,
        ushort Version,
        string SchemaId,
        DateTime MadeAtUtc,
        string AppVersion,
        string HkdfSalt,
        string VaultSlots);

    /// <summary>Derives the per-backup key from the vault data key and the header salt.</summary>
    public static byte[] DeriveKey(byte[] dataKey, byte[] salt) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, dataKey, 32, salt, HkdfInfo);

    /// <summary>The hash of the whole plain header, bound into every chunk's associated data.</summary>
    public static byte[] HeaderHash(byte[] prefixAndHeader)
    {
        var hash = SHA256.HashData(prefixAndHeader);
        return hash;
    }

    public static byte[] BuildHeaderPrefixAndJson(ushort version, string schemaId, DateTime madeAtUtc, string appVersion, byte[] salt, byte[] vaultSlots, out byte[] prefixAndHeader)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(new HeaderJson(
            Magic, version, schemaId,
            DateTime.SpecifyKind(madeAtUtc, DateTimeKind.Utc),
            appVersion, Convert.ToBase64String(salt), Convert.ToBase64String(vaultSlots)));
        var prefix = new byte[HeaderPrefixBytes];
        Encoding.ASCII.GetBytes(Magic).CopyTo(prefix, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(prefix.AsSpan(4), version);
        BinaryPrimitives.WriteUInt32LittleEndian(prefix.AsSpan(6), (uint)json.Length);
        prefixAndHeader = prefix.Concat(json).ToArray();
        return json;
    }

    public static (BackupHeader Header, byte[] PrefixAndHeader) ParseHeader(byte[] prefixAndHeader)
    {
        if (prefixAndHeader.Length < HeaderPrefixBytes)
        {
            throw new BackupFormatException(BackupFormatErrorKind.Damaged, "short header");
        }

        var magic = Encoding.ASCII.GetString(prefixAndHeader.AsSpan(0, 4));
        var version = BinaryPrimitives.ReadUInt16LittleEndian(prefixAndHeader.AsSpan(4));
        var length = BinaryPrimitives.ReadUInt32LittleEndian(prefixAndHeader.AsSpan(6));
        if (magic != Magic)
        {
            throw new BackupFormatException(BackupFormatErrorKind.Damaged, "bad magic");
        }

        if (version > CurrentVersion)
        {
            throw new BackupFormatException(BackupFormatErrorKind.NewerVersion, "newer format version");
        }

        if (length is 0 or > 1_000_000 || prefixAndHeader.Length < HeaderPrefixBytes + (long)length)
        {
            throw new BackupFormatException(BackupFormatErrorKind.Damaged, "bad header length");
        }

        HeaderJson json;
        try
        {
            json = JsonSerializer.Deserialize<HeaderJson>(prefixAndHeader.AsSpan(HeaderPrefixBytes, (int)length))
                ?? throw new BackupFormatException(BackupFormatErrorKind.Damaged, "empty header");
        }
        catch (JsonException)
        {
            throw new BackupFormatException(BackupFormatErrorKind.Damaged, "header json");
        }

        if (json.Magic != Magic || json.Version != version || json.Version > CurrentVersion)
        {
            throw new BackupFormatException(json.Version > CurrentVersion ? BackupFormatErrorKind.NewerVersion : BackupFormatErrorKind.Damaged, "header mismatch");
        }

        byte[] salt, slots;
        try
        {
            salt = Convert.FromBase64String(json.HkdfSalt);
            slots = Convert.FromBase64String(json.VaultSlots);
        }
        catch (FormatException)
        {
            throw new BackupFormatException(BackupFormatErrorKind.Damaged, "header encoding");
        }

        if (salt.Length != SaltBytes || slots.Length is 0 or > 100_000)
        {
            throw new BackupFormatException(BackupFormatErrorKind.Damaged, "header fields");
        }

        var header = new BackupHeader(version, json.SchemaId, json.MadeAtUtc, json.AppVersion, salt, slots);
        return (header, prefixAndHeader[..(int)(HeaderPrefixBytes + length)]);
    }

    public static byte[] ChunkAad(byte[] headerHash, long index, bool last)
    {
        var aad = new byte[32 + 8 + 1];
        headerHash.CopyTo(aad, 0);
        BinaryPrimitives.WriteInt64LittleEndian(aad.AsSpan(32), index);
        aad[40] = last ? (byte)1 : (byte)0;
        return aad;
    }

    public static byte[] ChunkNonce(long index)
    {
        var nonce = new byte[12];
        BinaryPrimitives.WriteInt64LittleEndian(nonce.AsSpan(0), index);
        // bytes 8..11 stay zero: the counter occupies the low 8 bytes, unique per chunk
        return nonce;
    }
}
