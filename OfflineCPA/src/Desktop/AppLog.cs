using System.Security.Cryptography;
using Application.Interfaces;
using Infrastructure.Options;
using Infrastructure.Pii;
using Infrastructure.Pii.Detectors;
using Microsoft.Extensions.Options;

namespace TrueBalance.Desktop;

/// <summary>
/// The app's own small log under the data folder. Every line passes the PII masker.
/// </summary>
internal static class AppLog
{
    private static readonly DesktopLog Log = new();
    private static IPiiMasker? _masker;

    public static void Start(string logFolder) => Log.Start(logFolder, Mask);

    public static void Info(string message) => Log.Info(message);

    public static void Error(string message) => Log.Error(message);

    public static void Error(string message, Exception exception) => Log.Error(message, exception);

    private static string Mask(string text)
    {
        try
        {
            _masker ??= new PiiMasker(
                Options.Create(new PiiOptions
                {
                    FingerprintKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                }),
                PiiDetectors.All());
            return _masker.Mask(text);
        }
        catch (Exception)
        {
            return "[log line withheld: masking failed]";
        }
    }
}
