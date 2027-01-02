using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>
/// BG-380: a card payment is never split. Dr card, Cr bank, the whole amount, through the real HTTP host and EF store on fresh
/// sole proprietor books. The overview lists the bank and the credit card; the preview creates nothing.
/// </summary>
public sealed class CardPaymentRouteTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 18);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-card-payment", Guid.NewGuid().ToString("N"));

    public CardPaymentRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<TestHost> OpenAsync()
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind = "sole-proprietor" });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        return host;
    }

    private static async Task<Guid> AccountAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    /// <summary>The raw signed balance from the ledger. Debits are positive. An account with no postings reads as zero.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
    {
        var row = (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? 0m : row.GetProperty("balance").GetDecimal();
    }

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    private static object Payment(Guid bank, Guid card, decimal amount, object entry) => new
    {
        date = Day.ToString("yyyy-MM-dd"), amount, cardAccountId = card, bankAccountId = bank, entry,
    };

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    [Fact]
    public async Task Fresh_books_list_the_bank_and_the_card_and_post_the_whole_payment_with_no_split()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var card = await AccountAsync(host, "2300");
        var body = Payment(bank, card, 250m, Mode("new"));

        var overview = await host.GetAsync("/api/guided/card-payments");
        Assert.Contains(overview.GetProperty("bankAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "1000");
        Assert.Contains(overview.GetProperty("cardAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "2300");

        var before = await EntryCountAsync(host);
        var preview = await host.PostAsync("/api/guided/card-payments/preview", body);
        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(2, preview.GetProperty("entry").GetProperty("lines").GetArrayLength());
        Assert.Equal(before, await EntryCountAsync(host));

        var saved = await host.PostAsync("/api/guided/card-payments", body);

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(before + 1, await EntryCountAsync(host));
        Assert.Equal(-250m, await BalanceAsync(host, "1000"));
        Assert.Equal(250m, await BalanceAsync(host, "2300"));
        Assert.Equal(0m, await BalanceAsync(host, "6350"));
    }
}
