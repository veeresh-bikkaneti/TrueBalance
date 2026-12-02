using System.Security.Cryptography;
using System.Text;

namespace Backend.Security;

/// <summary>
/// A random secret made when the server starts. It is kept in memory only, is written into the
/// served page, and every /api request must send it back. It is never logged.
/// </summary>
public sealed class LaunchToken
{
    private readonly string _value;

    public LaunchToken(string value)
    {
        _value = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The token as URL-safe base64 text, made from 256 random bits.</summary>
    public string Value => _value;

    public static LaunchToken Generate() =>
        new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_'));

    /// <summary>Compares in constant time, so a wrong token leaks nothing about the right one.</summary>
    public bool Matches(string? presented)
    {
        if (string.IsNullOrEmpty(presented))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(_value),
            Encoding.UTF8.GetBytes(presented));
    }
}
