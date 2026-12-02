using Application.Interfaces;
using Application.Uploads;
using Domain.Pii;

namespace Application.Privacy;

/// <summary>
/// Summarises what the masker found in stored uploads.
/// The vault opens a file by id and extension, so each allowed extension is tried.
/// The reply is counts plus a preview of kind, last four and token. No raw value and no file name.
/// </summary>
public sealed class GetPrivacyChecks(IDocumentVault vault, IPiiMasker masker, IUploadText text)
{
    public const int MaxPreview = 50;

    /// <summary>Same allow list as the vault. An image opens and then has no text reader.</summary>
    public static readonly string[] ExtensionsToTry =
        [".csv", ".ofx", ".qfx", ".pdf", ".png", ".jpg", ".jpeg"];

    public async Task<PrivacyCheckSummary> HandleAsync(IReadOnlyList<Guid> uploadIds, CancellationToken cancellationToken = default)
    {
        vault.EnsureUnlocked();
        var files = new List<PrivacyFileSummary>(uploadIds.Count);
        foreach (var id in uploadIds)
        {
            files.Add(await OneAsync(id, cancellationToken));
        }

        var counts = PrivacyCounts.None;
        foreach (var file in files)
        {
            counts = counts.Add(file.Counts);
        }

        return new PrivacyCheckSummary(files, new PrivacyTotal(files.Count, counts));
    }

    private async Task<PrivacyFileSummary> OneAsync(Guid id, CancellationToken cancellationToken)
    {
        foreach (var extension in ExtensionsToTry)
        {
            Stream? content;
            try
            {
                content = await vault.OpenReadAsync(id, extension, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not VaultLockedException)
            {
                return PrivacyFileSummary.Problem(id, "The file could not be read.");
            }

            if (content is null)
            {
                continue;
            }

            await using (content)
            {
                string? raw;
                try
                {
                    raw = await text.ReadAsync(content, extension, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    return PrivacyFileSummary.Problem(id, "The file could not be read.");
                }

                if (raw is null)
                {
                    return PrivacyFileSummary.Problem(id, "TrueBalance can't read that file for the privacy check.");
                }

                if (string.IsNullOrWhiteSpace(raw))
                {
                    return PrivacyFileSummary.Problem(id, "The file could not be read.");
                }

                return Summarize(id, masker.MaskDetailed(raw));
            }
        }

        return PrivacyFileSummary.Problem(id, "That file is not in the books.");
    }

    private static PrivacyFileSummary Summarize(Guid id, PiiMaskingResult masked)
    {
        var counts = new Dictionary<string, int>();
        var preview = new List<PrivacyPreviewItem>();
        foreach (var match in masked.Matches)
        {
            var bucket = PrivacyKinds.Bucket(match.Type);
            if (bucket is null)
            {
                continue;
            }

            counts[bucket] = counts.GetValueOrDefault(bucket) + 1;
            if (preview.Count >= MaxPreview)
            {
                continue;
            }

            var label = PrivacyKinds.Label(bucket);
            var last4 = match.Last4 ?? string.Empty;
            preview.Add(new PrivacyPreviewItem(label, last4, match.Token, $"{label} {match.Token}"));
        }

        return new PrivacyFileSummary(id, new PrivacyCounts(
            KindTally.Of(counts.GetValueOrDefault("tax")),
            KindTally.Of(counts.GetValueOrDefault("account")),
            KindTally.Of(counts.GetValueOrDefault("address")),
            KindTally.Of(counts.GetValueOrDefault("phone")),
            KindTally.Of(counts.GetValueOrDefault("email"))), preview);
    }
}
