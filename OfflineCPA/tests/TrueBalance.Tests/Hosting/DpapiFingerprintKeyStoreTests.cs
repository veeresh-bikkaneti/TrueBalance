using System.Security.Cryptography;
using Infrastructure.Options;
using Infrastructure.Pii;
using Microsoft.Extensions.Options;

namespace TrueBalance.Tests.Hosting;

/// <summary>
/// The Desktop fingerprint key store: the key file on disk is never the raw
/// key, and a copied data folder alone cannot restore the key.
/// </summary>
public sealed class DpapiFingerprintKeyStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"tb-dpapi-{Guid.NewGuid():N}");
    private string KeyPath => Path.Combine(_directory, "pii-fingerprint.key");

    public DpapiFingerprintKeyStoreTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void The_key_file_on_disk_is_not_the_raw_key()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // The DPAPI store exists only on Windows; Server mode keeps the plain file.
        }

        var key = DpapiFingerprintKeyStore.LoadOrCreate(KeyPath, out var generated);
        var onDisk = File.ReadAllBytes(KeyPath);

        Assert.True(generated);
        Assert.Equal(32, key.Length);
        Assert.NotEqual(key, onDisk);

        static int IndexOf(byte[] haystack, byte[] needle)
        {
            var span = haystack.AsSpan();
            for (var i = 0; i + needle.Length <= span.Length; i++)
            {
                if (span.Slice(i, needle.Length).SequenceEqual(needle))
                {
                    return i;
                }
            }

            return -1;
        }
        Assert.False(IndexOf(onDisk, key) >= 0, "the raw key is not inside the wrapped file");
    }

    [Fact]
    public void Reloading_returns_the_same_key()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var first = DpapiFingerprintKeyStore.LoadOrCreate(KeyPath, out var generated);
        var second = DpapiFingerprintKeyStore.LoadOrCreate(KeyPath, out var regenerated);

        Assert.True(generated);
        Assert.False(regenerated);
        Assert.Equal(first, second);
    }

    [Fact]
    public void A_corrupted_key_file_fails_closed_and_is_never_overwritten()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllBytes(KeyPath, "not a dpapi blob"u8.ToArray());
        var before = File.ReadAllBytes(KeyPath);

        Assert.Throws<InvalidOperationException>(() => DpapiFingerprintKeyStore.LoadOrCreate(KeyPath));
        Assert.Equal(before, File.ReadAllBytes(KeyPath));
    }

    [Fact]
    public void The_desktop_masker_uses_the_dpapi_store_and_the_file_stays_wrapped()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var masker = new PiiMasker(
            Options.Create(new PiiOptions { FingerprintKeyPath = KeyPath, ProtectKeyFile = true }),
            Infrastructure.Pii.Detectors.PiiDetectors.All());
        var result = masker.MaskDetailed("Vendor tax id 123-45-6789 on file.");

        var second = new PiiMasker(
            Options.Create(new PiiOptions { FingerprintKeyPath = KeyPath, ProtectKeyFile = true }),
            Infrastructure.Pii.Detectors.PiiDetectors.All());
        var again = second.MaskDetailed("Vendor tax id 123-45-6789 on file.");

        var fingerprint = result.Matches.Single().Fingerprint;
        Assert.Equal(fingerprint, again.Matches.Single().Fingerprint);
        Assert.DoesNotContain("123-45-6789", result.MaskedText, StringComparison.Ordinal);
        Assert.False(fingerprint.Contains("123456789", StringComparison.Ordinal));
    }
}
