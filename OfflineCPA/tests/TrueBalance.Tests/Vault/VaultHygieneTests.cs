using System.Text;
using Application.Uploads;
using Infrastructure.Options;
using Infrastructure.Vault;
using Microsoft.Extensions.Options;

namespace TrueBalance.Tests.Vault;

public sealed class VaultHygieneTests : IDisposable
{
    private const string Passphrase = "fake passphrase for tests";
    private readonly string _root = Directory.CreateTempSubdirectory("tb-vault-hygiene-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private EncryptedFileVault NewVault() =>
        new(Options.Create(new UploadOptions { Directory = _root }));

    private async Task<EncryptedFileVault> UnlockedAsync()
    {
        var vault = NewVault();
        await vault.UnlockAsync(Passphrase);
        return vault;
    }

    private static async Task<string> SaveTextAsync(EncryptedFileVault vault, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var stored = await vault.SaveAsync(new MemoryStream(bytes), bytes.Length, "note.csv", "text/csv");
        return stored.SafeFileName;
    }

    private static void CopyPlain(string root, string safeName, string text)
    {
        var dir = Path.Combine(root, "processed");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, safeName), text);
    }

    [Fact]
    public async Task Plain_files_with_a_sealed_copy_are_removed_only_after_it_opens()
    {
        var vault = await UnlockedAsync();
        var kept = await SaveTextAsync(vault, "keep this note");
        var gone = await SaveTextAsync(vault, "remove this note");
        CopyPlain(_root, kept, "keep this note");
        CopyPlain(_root, gone, "remove this note");
        CopyPlain(_root, "not-sealed.csv", "no sealed copy");
        File.WriteAllBytes(Path.Combine(_root, "damaged.csv.enc"), [1, 2, 3]);
        CopyPlain(_root, "damaged.csv", "cannot open");

        var report = await vault.SweepProcessedOriginalsAsync();

        Assert.Equal(3, report.Count);
        Assert.Contains("3 plain files in processed have a sealed copy", report.Sentence);
        Assert.Contains("2 were removed", report.Sentence);
        Assert.False(File.Exists(Path.Combine(_root, "processed", gone)));
        Assert.False(File.Exists(Path.Combine(_root, "processed", kept)));
        Assert.True(File.Exists(Path.Combine(_root, "processed", "not-sealed.csv")));
        Assert.True(File.Exists(Path.Combine(_root, "processed", "damaged.csv")));
        Assert.Single(File.ReadAllLines(Path.Combine(_root, "audit.log")));
    }

    [Fact]
    public async Task Rotation_resumes_after_a_stop_and_retires_the_old_key_only_after_both_open()
    {
        var first = await UnlockedAsync();
        var one = await SaveTextAsync(first, "first file");
        var two = await SaveTextAsync(first, "second file");
        first.ThrowAfterSealedFiles = 1;

        await Assert.ThrowsAsync<InvalidOperationException>(() => first.RotateDataKeyAsync(Passphrase));
        Assert.Equal("Interrupted", first.RotationPhase);

        var second = NewVault();
        await second.RotateDataKeyAsync(Passphrase);

        Assert.Equal("Old key retired", second.RotationPhase);
        Assert.Equal("first file", await ReadAsync(second, one));
        Assert.Equal("second file", await ReadAsync(second, two));
        Assert.Single(File.ReadAllLines(Path.Combine(_root, "audit.log")));
        Assert.False(Directory.GetFiles(_root, "*.old").Any());
    }

    [Fact]
    public async Task Rotation_clears_a_recovery_code_that_still_holds_the_old_key()
    {
        var vault = await UnlockedAsync();
        await SaveTextAsync(vault, "kept");
        var code = await vault.CreateRecoveryCodeAsync(Passphrase);

        var sentence = await vault.RotateDataKeyAsync(Passphrase);

        Assert.Contains("recovery code no longer works", sentence);
        var again = NewVault();
        await Assert.ThrowsAsync<VaultException>(() => again.RecoverAsync(code, "another passphrase"));
    }

    [Fact]
    public async Task Rotation_rolls_back_when_the_new_key_cannot_resume()
    {
        var first = await UnlockedAsync();
        var one = await SaveTextAsync(first, "first file");
        var two = await SaveTextAsync(first, "second file");
        first.ThrowAfterSealedFiles = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.RotateDataKeyAsync(Passphrase));
        first.DamageRotationKey();

        var second = NewVault();
        await second.RotateDataKeyAsync(Passphrase);

        Assert.Equal("Idle", second.RotationPhase);
        Assert.Equal("first file", await ReadAsync(second, one));
        Assert.Equal("second file", await ReadAsync(second, two));
    }

    private static async Task<string> ReadAsync(EncryptedFileVault vault, string safeName)
    {
        var id = Guid.ParseExact(Path.GetFileNameWithoutExtension(safeName), "N");
        await using var stream = await vault.OpenReadAsync(id, Path.GetExtension(safeName));
        Assert.NotNull(stream);
        return await new StreamReader(stream!).ReadToEndAsync();
    }
}
