using System.Net;
using System.Net.Http.Json;
using Application.Interfaces;
using Application.Uploads;
using Backend.Endpoints;
using Infrastructure.Throttle;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Vault;

public sealed class WrongTryTests
{
    private const string Right = "correct passphrase!!";
    private const string Wrong = "wrong passphrase!!";

    [Fact]
    public void Waits_double_after_three_wrong_answers_and_a_right_answer_resets_only_that_count()
    {
        var clock = new FakeClock();
        var throttle = new WrongTryThrottle(clock);

        Assert.Null(throttle.PassphraseWaitSeconds());
        throttle.PassphraseFailed();
        throttle.PassphraseFailed();
        Assert.Null(throttle.PassphraseWaitSeconds());
        throttle.PassphraseFailed();
        Assert.Equal(1, throttle.PassphraseWaitSeconds());
        Assert.Null(throttle.RecoveryWaitSeconds());

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(throttle.PassphraseWaitSeconds());
        throttle.PassphraseFailed();
        Assert.Equal(2, throttle.PassphraseWaitSeconds());

        clock.Advance(TimeSpan.FromSeconds(2));
        throttle.PassphraseSucceeded();
        Assert.Null(throttle.PassphraseWaitSeconds());
        throttle.PassphraseFailed();
        throttle.PassphraseFailed();
        Assert.Null(throttle.PassphraseWaitSeconds());

        for (var i = 0; i < 12; i++)
        {
            throttle.RecoveryFailed();
        }

        Assert.Equal(300, throttle.RecoveryWaitSeconds());
        Assert.Null(throttle.PassphraseWaitSeconds());
    }

    [Fact]
    public async Task The_fourth_wrong_unlock_waits_without_checking_and_recovery_is_a_separate_count()
    {
        var clock = new FakeClock();
        var probe = new ProbeVault();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IVaultControl>(probe);
        builder.Services.AddSingleton<IClock>(clock);
        builder.Services.AddSingleton<IWrongTryThrottle, WrongTryThrottle>();
        new VaultEndpoints().AddServices(builder.Services);
        await using var app = builder.Build();
        new VaultEndpoints().Map(app);
        await app.StartAsync();
        var client = app.GetTestClient();

        for (var i = 0; i < 3; i++)
        {
            var wrong = await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Wrong });
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        Assert.Equal(3, probe.UnlockCalls);
        var slowed = await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Right });
        Assert.Equal(HttpStatusCode.TooManyRequests, slowed.StatusCode);
        Assert.Equal("1", Assert.Single(slowed.Headers.GetValues("Retry-After")));
        Assert.Contains("Try again in 0:01", await slowed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(3, probe.UnlockCalls);
        Assert.NotEqual(Right, probe.LastUnlock);

        clock.Advance(TimeSpan.FromSeconds(1));
        var opened = await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Right });
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        Assert.Equal(4, probe.UnlockCalls);

        // A right answer cleared the count, so the next wrong answers are checked again.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Wrong })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Wrong })).StatusCode);
        Assert.Equal(6, probe.UnlockCalls);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/vault/recover", new { recoveryCode = "nope", newPassphrase = Right })).StatusCode);
        }

        var recoverSlowed = await client.PostAsJsonAsync("/api/vault/recover", new { recoveryCode = "nope", newPassphrase = Right });
        Assert.Equal(HttpStatusCode.TooManyRequests, recoverSlowed.StatusCode);
        Assert.Equal(3, probe.RecoverCalls);

        // Wrong recovery codes do not slow the passphrase, and the other way round.
        var unlockStillChecked = await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Right });
        Assert.Equal(HttpStatusCode.OK, unlockStillChecked.StatusCode);
        Assert.Equal(7, probe.UnlockCalls);

        var change = await client.PostAsJsonAsync("/api/vault/change-passphrase", new { currentPassphrase = Wrong, newPassphrase = Right });
        Assert.Equal(HttpStatusCode.BadRequest, change.StatusCode);
        Assert.Equal(1, probe.ChangeCalls);
    }

    private sealed class ProbeVault : IVaultControl
    {
        public int UnlockCalls { get; private set; }
        public int ChangeCalls { get; private set; }
        public int RecoverCalls { get; private set; }
        public string? LastUnlock { get; private set; }
        public bool Created => true;
        public bool Unlocked { get; private set; }

        public void Lock() => Unlocked = false;

        public Task SetupAsync(string passphrase, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<int> UnlockAsync(string passphrase, CancellationToken cancellationToken = default)
        {
            UnlockCalls++;
            LastUnlock = passphrase;
            if (passphrase != Right)
            {
                throw new VaultException("That passphrase does not open the books.");
            }

            Unlocked = true;
            return Task.FromResult(0);
        }

        public Task ChangePassphraseAsync(string currentPassphrase, string newPassphrase, CancellationToken cancellationToken = default)
        {
            ChangeCalls++;
            throw new VaultException("That passphrase does not open the books.");
        }

        public Task<string> CreateRecoveryCodeAsync(string passphrase, CancellationToken cancellationToken = default) =>
            Task.FromResult("AAAA-BBBB-CCCC-DDDD-EEEE-FFFF-0000-1111");

        public Task<int> RecoverAsync(string recoveryCode, string newPassphrase, CancellationToken cancellationToken = default)
        {
            RecoverCalls++;
            throw new VaultException("That passphrase does not open the books.");
        }

        public Task<int> PurgeOriginalsAsync(IReadOnlyCollection<Guid> documentIds,
            CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task<IReadOnlyCollection<Guid>> StoredDocumentIdsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<Guid>>(Array.Empty<Guid>());
    }
}
