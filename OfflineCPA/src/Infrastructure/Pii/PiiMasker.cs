using System.Security.Cryptography;
using Application.Interfaces;
using Domain.Pii;
using Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Infrastructure.Pii;

/// <summary>
/// The adapter behind <see cref="IPiiMasker"/>: it owns the local key and
/// the detector set and delegates all decisions to the domain
/// <see cref="PiiPolicy"/>. The key comes from configuration when set;
/// otherwise it is generated once and kept in a machine-local file, so
/// fingerprints survive restarts.
/// </summary>
public sealed class PiiMasker : IPiiMasker
{
    private readonly PiiOptions _settings;
    private readonly IReadOnlyList<IPiiDetector> _detectors;
    private readonly IKnownPersonNames? _books;

    /// <summary>The configured key, when Pii:FingerprintKey is set; never replaced by Reload.</summary>
    private readonly byte[]? _configuredKey;

    private volatile PiiPolicy _policy;
    private IReadOnlyList<string>? _overrideNames;
    private string? _businessName;

    /// <summary>The key file name when this instance created it, else null.</summary>
    public string? GeneratedKeyFile { get; }

    public PiiMasker(IOptions<PiiOptions> options, IEnumerable<IPiiDetector> detectors, IKnownPersonNames? knownNames = null)
    {
        _books = knownNames;
        _settings = options.Value;
        _detectors = detectors.ToList();

        if (string.IsNullOrWhiteSpace(_settings.FingerprintKey))
        {
            _configuredKey = null;
            var key = LoadKey(out var generated);
            GeneratedKeyFile = generated ? Path.GetFileName(_settings.FingerprintKeyPath) : null;
            _policy = new PiiPolicy(key, _detectors);
            CryptographicOperations.ZeroMemory(key);
        }
        else
        {
            byte[] key;
            try
            {
                key = Convert.FromBase64String(_settings.FingerprintKey);
            }
            catch (FormatException)
            {
                throw new InvalidOperationException(
                    "Pii:FingerprintKey must be base64. Generate one with: openssl rand -base64 32");
            }

            if (key.Length < 16)
            {
                throw new InvalidOperationException("Pii:FingerprintKey must hold at least 16 bytes.");
            }

            _configuredKey = key;
            _policy = new PiiPolicy(key, _detectors);
        }
    }

    /// <summary>Names masked on later passes. A business name in the list is left readable.</summary>
    public void SetKnownNames(IEnumerable<string>? names, string? businessName = null)
    {
        _overrideNames = names?.ToArray();
        _businessName = businessName;
        PushNames();
    }

    public string Mask(string text)
    {
        PushNames();
        return _policy.Mask(text).MaskedText;
    }

    public string MaskForDisplay(string text)
    {
        PushNames();
        return _policy.Mask(text, knownTokens: VendorTokens()).MaskedText;
    }

    public string MaskLike(string text, string stored)
    {
        PushNames();
        return _policy.MaskLike(text, stored);
    }

    // Loading tokens runs SQL, and the SQL log masks its own lines: same guard as PushNames.
    private IReadOnlyList<string> VendorTokens()
    {
        if (_books is null || _pushDepth > 0)
        {
            return [];
        }

        _pushDepth++;
        try
        {
            return _books.Tokens();
        }
        finally
        {
            _pushDepth--;
        }
    }

    public PiiMaskingResult MaskDetailed(string text)
    {
        PushNames();
        return _policy.Mask(text);
    }

    /// <summary>
    /// Reads the key file again, for after a restore wrote the backup's key through the host
    /// store. A key set in configuration is never replaced.
    /// </summary>
    public void Reload()
    {
        if (_configuredKey is not null)
        {
            return;
        }

        var key = LoadKey(out _);
        _policy = new PiiPolicy(key, _detectors);
        CryptographicOperations.ZeroMemory(key);
        PushNames();
    }

    // Same-thread only. A mask call while Current() is still loading names
    // (the SQL log masks, which loads names again) must not call Current() again.
    [ThreadStatic]
    private static int _pushDepth;

    private void PushNames()
    {
        if (_pushDepth > 0)
        {
            return;
        }

        if (_overrideNames is null && _books is null && _businessName is null)
        {
            return;
        }

        _pushDepth++;
        try
        {
            IEnumerable<string> names = _overrideNames ?? [];
            if (_books is not null)
            {
                names = _overrideNames is null ? _books.Current() : names.Concat(_books.Current());
            }

            _policy.SetKnownNames(names, _businessName);
            foreach (var detector in _detectors)
            {
                if (detector is Detectors.PersonNameDetector person)
                {
                    person.SetKnownNames(names, _businessName);
                }
            }
        }
        finally
        {
            _pushDepth--;
        }
    }

    private byte[] LoadKey(out bool generated)
    {
        return _settings.ProtectKeyFile
            ? DpapiFingerprintKeyStore.LoadOrCreate(_settings.FingerprintKeyPath, out generated)
            : LocalFingerprintKeyStore.LoadOrCreate(_settings.FingerprintKeyPath, out generated);
    }
}
