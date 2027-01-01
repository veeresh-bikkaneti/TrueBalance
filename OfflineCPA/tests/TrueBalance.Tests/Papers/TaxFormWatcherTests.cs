using System.Text;
using Application.Interfaces;
using Application.Papers.Ports;
using Backend.Services;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Papers.Readers;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// TD-181/TD-182, the watched-folder route: a W-2 dropped in the input folder is kept as a masked copy,
/// it is never queued as an import, and no copy of its original bytes is left under the app's folder.
/// Synthetic fixture only.
/// </summary>
public class TaxFormWatcherTests
{
    private const string Ssn = "123-45-6789";

    [Fact]
    public async Task Upload_route_keeps_a_W2_as_a_masked_copy_and_leaves_no_original_bytes_on_disk()
    {
        var root = Path.Combine(Path.GetTempPath(), "tb-w2-upload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var pdf = FakePdf.WithWords((50.0, 700.0, "Wage and Tax Statement"),
            (50.0, 670.0, $"Employee's social security number {Ssn}"));

        await using (var host = await Contract.TestHost.OpenAsync(root))
        {
            var answer = await host.ImportUploadAsync(pdf, "w2-upload.pdf", "application/pdf");
            Assert.Equal("Tax form kept as a masked copy.", answer.GetProperty("message").GetString());
        }

        var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            Assert.False(ms.ToArray().AsSpan().IndexOf(pdf) >= 0, "original bytes found under the app folder");
        }
    }

    [Fact]
    public async Task Watcher_keeps_a_W2_as_a_masked_copy_and_leaves_no_original_bytes_on_disk()
    {
        var root = Path.Combine(Path.GetTempPath(), "tb-w2-watch-" + Guid.NewGuid().ToString("N"));
        var input = Path.Combine(root, "input");
        Directory.CreateDirectory(input);
        try
        {
            var pdf = FakePdf.WithWords((50.0, 700.0, "Wage and Tax Statement"),
                (50.0, 670.0, $"Employee's social security number {Ssn}"));
            var inputFile = Path.Combine(input, "w2-watch.pdf");
            await File.WriteAllBytesAsync(inputFile, pdf);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Bookkeeping:InputDirectory"] = input })
                .Build();
            var services = new ServiceCollection();
            var dbName = Guid.NewGuid().ToString("N");
            services.AddDbContext<OfflineCPADbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddOptions();
            services.AddSingleton(Microsoft.Extensions.Options.Options.Create(
                new Infrastructure.Options.UploadOptions { Directory = Path.Combine(root, "vault") }));
            services.AddInfrastructureAdapterModules();
            services.AddScoped<Application.Imports.QueueImport>();
            services.AddScoped<Application.Papers.IngestPapers>();
            using var provider = services.BuildServiceProvider();
            await provider.GetRequiredService<IVaultControl>().UnlockAsync("fake passphrase for tests");

            await new LocalFileProcessorService(NullLogger<LocalFileProcessorService>.Instance, config, provider)
                .ProcessFilesAsync(CancellationToken.None);

            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            Assert.Empty(db.ImportBatches);
            Assert.Empty(db.StagedRows);
            Assert.False(File.Exists(inputFile));

            var paper = Assert.Single(await scope.ServiceProvider.GetRequiredService<IPaperStore>().ListAsync());
            await using var kept = await scope.ServiceProvider.GetRequiredService<IDocumentVault>().OpenReadAsync(paper.Id, ".txt")
                ?? throw new InvalidOperationException("The kept file is missing.");
            using var ms = new MemoryStream();
            await kept.CopyToAsync(ms);
            var keptText = Encoding.UTF8.GetString(ms.ToArray());
            Assert.DoesNotContain(Ssn, keptText);
            Assert.Contains("Wage and Tax Statement", keptText);

            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                Assert.False(File.ReadAllBytes(file).AsSpan().IndexOf(pdf) >= 0, "original bytes found under the app folder");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
