using System.Collections.Concurrent;
using System.Net;
using Backend.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TrueBalance.Tests.Security;

/// <summary>
/// Sends a fake upload whose query, file name and body carry a fake SSN and a fake account number,
/// then checks the captured log. The filter line is the same one Program.cs uses for the request log.
/// </summary>
public class UploadLogTests
{
    private const int Port = 5080;
    private const string Token = "log-test-token-0123456789abcdefghijklmnopqrstuvwxyzAB";
    private const string FakeSsn = "123-45-6789";
    private const string FakeAccount = "9876543210";
    private const string FakeFileName = "statement-for-123-45-6789.csv";

    private sealed class CapturingLogger(ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lines.Enqueue(formatter(state, exception));
        }
    }

    private sealed class CapturingProvider(ConcurrentQueue<string> lines) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(lines);

        public void Dispose()
        {
        }
    }

    [Fact]
    public async Task A_fake_upload_leaves_no_ssn_account_number_file_name_or_token_in_the_log()
    {
        var lines = new ConcurrentQueue<string>();
        var options = new LocalServerOptions { Port = Port };
        using var host = await new HostBuilder()
            .UseEnvironment("Production")
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.SetMinimumLevel(LogLevel.Trace);
                logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
                logging.Services.AddSingleton<ILoggerProvider>(new CapturingProvider(lines));
            })
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddSingleton(options);
                    services.AddSingleton(new LaunchToken(Token));
                })
                .Configure(app =>
                {
                    app.UseMiddleware<SecurityHeadersMiddleware>();
                    app.UseMiddleware<LocalRequestGuardMiddleware>();
                    app.Run(async context =>
                    {
                        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Test.Upload");
                        var form = await context.Request.ReadFormAsync();
                        logger.LogInformation("Upload received");
                        context.Response.StatusCode = 200;
                        await context.Response.WriteAsync($"read {form.Files.Single().Length} bytes");
                    });
                }))
            .StartAsync();

        using var client = host.GetTestClient();
        client.BaseAddress = new Uri($"http://127.0.0.1:{Port}");
        var content = new MultipartFormDataContent();
        content.Add(new StringContent($"ssn,{FakeSsn}\naccount,{FakeAccount}\n"), "file", FakeFileName);
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/upload?ssn={FakeSsn}&account={FakeAccount}") { Content = content };
        request.Headers.Add(LocalRequestGuardMiddleware.TokenHeader, Token);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var log = string.Join("\n", lines);
        // Positive control: the capture works, so the checks below are not passing on an empty log.
        Assert.Contains("Upload received", log);
        Assert.DoesNotContain(FakeSsn, log);
        Assert.DoesNotContain(FakeAccount, log);
        Assert.DoesNotContain(FakeFileName, log);
        Assert.DoesNotContain(Token, log);
    }
}
