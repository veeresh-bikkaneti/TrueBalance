using Application.Interfaces;
using Backend.Extensions;
using Backend.Hosting;
using Backend.Security;
using Infrastructure.Options;
using Infrastructure.Pii;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Hosting;

/// <summary>
/// The Desktop log sink: one rolling file behind the PII redaction provider,
/// at Warning and above, kept for the retention span.
/// </summary>
public sealed class DesktopLogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"tb-logs-{Guid.NewGuid():N}");
    private string LogsFolder => Path.Combine(_directory, "logs");

    public DesktopLogTests() => Directory.CreateDirectory(LogsFolder);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static IPiiMasker Masker() => new PiiMasker(
        Options.Create(new PiiOptions { FingerprintKey = FakePii.TestKeyBase64 }),
        Infrastructure.Pii.Detectors.PiiDetectors.All());

    [Fact]
    public void A_desktop_log_line_with_raw_pii_comes_out_masked()
    {
        var masker = Masker();

        using var factory = LoggerFactory.Create(builder =>
        {
            builder.AddProvider(new PiiRedactionLoggerProvider(
                new RollingFileLoggerProvider(LogsFolder), masker));
            builder.SetMinimumLevel(LogLevel.Trace);
        });

        var logger = factory.CreateLogger("Desktop");
        logger.LogError(
            "Import failed: ssn 123-45-6789, account 4147-1234-5678-9012, call 555-867-5309, email jane.doe@example.com");

        var contents = string.Join("\n", Directory.GetFiles(LogsFolder).Select(File.ReadAllText));
        Assert.Contains("Import failed", contents);
        Assert.DoesNotContain("123-45-6789", contents);
        Assert.DoesNotContain("4147-1234-5678-9012", contents);
        Assert.DoesNotContain("555-867-5309", contents);
        Assert.DoesNotContain("jane.doe@example.com", contents);
    }

    [Fact]
    public async Task A_desktop_request_with_fake_pii_leaves_no_ssn_account_number_file_name_or_token_in_the_file()
    {
        // Same shape as the upload log test, but the sink is the Desktop one:
        // the rolling file behind the PII redaction provider, at Warning and
        // above, with the request log filtered the way BackendHost filters it.
        const string fakeSsn = "123-45-6789";
        const string fakeAccount = "9876543210";
        const string fakeFileName = "statement-for-123-45-6789.csv";
        var token = new LaunchToken("log-test-token-0123456789abcdefghijklmnopqrstuvwxyzAB");
        var options = new LocalServerOptions { Port = 5081 };

        var host = await new HostBuilder()
            .UseEnvironment("Production")
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.SetMinimumLevel(LogLevel.Warning);
                logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
                logging.Services.AddSingleton<ILoggerProvider>(sp => new PiiRedactionLoggerProvider(
                    new RollingFileLoggerProvider(LogsFolder), Masker()));
            })
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddSingleton(options);
                    services.AddSingleton(token);
                })
                .Configure(app =>
                {
                    app.UseMiddleware<SecurityHeadersMiddleware>();
                    app.UseMiddleware<LocalRequestGuardMiddleware>();
                    app.Run(async context =>
                    {
                        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Test.Desktop");
                        var form = await context.Request.ReadFormAsync();
                        logger.LogWarning("Upload received");
                        context.Response.StatusCode = 200;
                        await context.Response.WriteAsync($"read {form.Files.Single().Length} bytes");
                    });
                }))
            .StartAsync();

        using var client = host.GetTestClient();
        client.BaseAddress = new Uri("http://127.0.0.1:5081");
        var content = new MultipartFormDataContent();
        content.Add(new StringContent($"ssn,{fakeSsn}\naccount,{fakeAccount}\n"), "file", fakeFileName);
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/upload?ssn={fakeSsn}&account={fakeAccount}") { Content = content };
        request.Headers.Add(LocalRequestGuardMiddleware.TokenHeader, token.Value);

        var response = await client.SendAsync(request);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var log = string.Join("\n", Directory.GetFiles(LogsFolder).Select(File.ReadAllText));
        // Positive control: the capture works, so the checks below are not passing on an empty file.
        Assert.Contains("Upload received", log);
        Assert.DoesNotContain(fakeSsn, log);
        Assert.DoesNotContain(fakeAccount, log);
        Assert.DoesNotContain(fakeFileName, log);
        Assert.DoesNotContain(token.Value, log);
    }

    [Fact]
    public void Warnings_are_kept_and_noise_is_not()
    {
        using var factory = LoggerFactory.Create(builder =>
        {
            builder.AddProvider(new PiiRedactionLoggerProvider(
                new RollingFileLoggerProvider(LogsFolder), Masker()));
            builder.SetMinimumLevel(LogLevel.Trace);
        });

        var logger = factory.CreateLogger("Desktop");
        logger.LogInformation("noise that stays out");
        logger.LogWarning("kept warning");

        var contents = string.Join("\n", Directory.GetFiles(LogsFolder).Select(File.ReadAllText));
        Assert.Contains("kept warning", contents);
        Assert.DoesNotContain("noise that stays out", contents);
    }

    [Fact]
    public void Old_log_files_are_removed_after_the_retention_span()
    {
        var oldFile = Path.Combine(LogsFolder, "truebalance-20200101.log");
        File.WriteAllText(oldFile, "old\n");

        using var provider = new RollingFileLoggerProvider(LogsFolder, retention: TimeSpan.FromDays(1));
        provider.CreateLogger("Desktop").LogError("today's line");

        Assert.False(File.Exists(oldFile), "a file older than the retention span is removed");
        Assert.Single(Directory.GetFiles(LogsFolder));
    }
}
