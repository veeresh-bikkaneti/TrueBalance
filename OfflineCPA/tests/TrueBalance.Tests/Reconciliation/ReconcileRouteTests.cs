using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reconciliation;

/// <summary>
/// BG-237 round 13, through the real HTTP host from fresh books: reconciliation undo was
/// unreachable — ReconcileAccount.UndoAsync existed but no route mapped it, the screen had
/// only "Finish reconciliation", and EnsureEntryEditableAsync had no caller, so the audit
/// action ReconciliationUndone could never occur and reconciled-period entries were never
/// actually protected. These tests finish, undo and re-finish over the wire, and prove the
/// reverse route refuses an entry in a reconciled period until the undo lifts the block.
/// </summary>
public sealed class ReconcileRouteTests : IDisposable
{
    private const string EndDate = "2026-01-31";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-reconcile-route", Guid.NewGuid().ToString("N"));

    public ReconcileRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    /// <summary>A posted entry dated in January 2026 that moves 100 into the bank account.</summary>
    private static async Task<Guid> PostJanuaryEntryAsync(TestHost host, Guid bank, Guid expense)
    {
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "Fake January entry",
            lines = new[]
            {
                new { accountId = bank, amount = 100.00m },
                new { accountId = expense, amount = -100.00m },
            },
        });
        var id = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{id}/post");
        return id;
    }

    private static async Task<(Guid Bank, Guid Expense)> AccountsAsync(TestHost host)
    {
        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();
        var expense = accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == "expense")
            .GetProperty("accountId").GetGuid();
        return (bank, expense);
    }

    /// <summary>Finishes the bank account through January with the one posted line cleared.</summary>
    private static Task FinishJanuaryAsync(TestHost host, Guid bank, Guid entryId)
        => host.PostAsync($"/api/reconcile/accounts/{bank}/finish", new
        {
            statementEndDate = EndDate,
            statementEndingBalance = 100.00m,
            clearedEntryIds = new[] { entryId },
        });

    [Fact]
    public async Task Undo_is_refused_when_there_is_nothing_to_undo()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var (bank, _) = await AccountsAsync(host);

        var response = await host.PostResponseAsync($"/api/reconcile/accounts/{bank}/undo",
            new { statementEndDate = EndDate });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await TestHost.BodyAsync(response);
        Assert.Contains("There is no reconciliation to undo.", body);
    }

    [Fact]
    public async Task Finish_undo_and_refinish_flip_the_status_and_write_the_audit_rows()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var (bank, expense) = await AccountsAsync(host);
        var entryId = await PostJanuaryEntryAsync(host, bank, expense);

        var status = await host.GetAsync($"/api/reconcile/accounts/{bank}/status?through={EndDate}");
        Assert.False(status.GetProperty("reconciled").GetBoolean());

        await FinishJanuaryAsync(host, bank, entryId);
        status = await host.GetAsync($"/api/reconcile/accounts/{bank}/status?through={EndDate}");
        Assert.True(status.GetProperty("reconciled").GetBoolean());

        var undone = await host.PostAsync($"/api/reconcile/accounts/{bank}/undo", new { statementEndDate = EndDate });
        Assert.Equal(EndDate, undone.GetProperty("statementEndDate").GetString());

        status = await host.GetAsync($"/api/reconcile/accounts/{bank}/status?through={EndDate}");
        Assert.False(status.GetProperty("reconciled").GetBoolean());

        // The undo wrote its own audit row with the plain details sentence.
        var audit = await host.GetAsync("/api/ledger/audit");
        var row = audit.EnumerateArray().First(r => r.GetProperty("action").GetString() == "ReconciliationUndone");
        Assert.Contains("reconciliation through 2026-01-31 undone", row.GetProperty("details").GetString());

        // A second undo refuses: the newest marker is already the undo.
        var again = await host.PostResponseAsync($"/api/reconcile/accounts/{bank}/undo",
            new { statementEndDate = EndDate });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);

        // Re-finishing works and raises the marker again (undo-then-refinish).
        await FinishJanuaryAsync(host, bank, entryId);
        status = await host.GetAsync($"/api/reconcile/accounts/{bank}/status?through={EndDate}");
        Assert.True(status.GetProperty("reconciled").GetBoolean());
    }

    [Fact]
    public async Task Undo_lifts_the_edit_block_on_the_reverse_route()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var (bank, expense) = await AccountsAsync(host);
        var entryId = await PostJanuaryEntryAsync(host, bank, expense);
        await FinishJanuaryAsync(host, bank, entryId);

        // The reconciled period protects the entry: the register's reverse route refuses it.
        var blocked = await host.PostResponseAsync($"/api/ledger/entries/{entryId}/reverse",
            new { reversalDate = "2026-01-20", memo = "Fake correction" });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains("reconciled period", await TestHost.BodyAsync(blocked));

        // Undo lifts the block: the same reverse now succeeds.
        await host.PostAsync($"/api/reconcile/accounts/{bank}/undo", new { statementEndDate = EndDate });
        var reversed = await host.PostAsync($"/api/ledger/entries/{entryId}/reverse",
            new { reversalDate = "2026-01-20", memo = "Fake correction" });
        Assert.NotEqual(Guid.Empty, reversed.GetProperty("id").GetGuid());
    }
}
