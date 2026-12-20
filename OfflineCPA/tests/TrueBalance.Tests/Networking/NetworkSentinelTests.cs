using Application.Ledger;
using Domain.Entities;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Networking;

/// <summary>
/// Network sentinel: while the main flows run, this test process must not
/// open a socket to a non-loopback address. On Linux (CI) the harness watches
/// /proc/net/tcp and /proc/net/tcp6 but only counts rows whose inode belongs
/// to a socket owned by this process (collected from /proc/self/fd), so other
/// processes' connections cannot fail the test. Loopback is still allowed
/// because the database itself may listen there.
/// On Windows the same check reads <c>netstat -ano -p tcp</c> for rows with this
/// process id. On other systems it returns early; the
/// architecture test <see cref="TrueBalance.Tests.Ledger.LedgerArchitectureTests.Only_networking_modules_reference_http_or_sockets"/>
/// covers the type-level rule instead.
/// </summary>
public class NetworkSentinelTests
{
    [Fact]
    public async Task Main_flows_open_no_network_sockets()
    {
        var onLinux = File.Exists("/proc/net/tcp");
        if (!onLinux && !OperatingSystem.IsWindows())
            return; // Only Linux (/proc) and Windows (netstat) are watched; the architecture test covers the rest.
        if (onLinux && !Directory.Exists(ProcFdRoot))
            Assert.Fail("/proc/net/tcp exists but " + ProcFdRoot + " does not; the own-socket filter cannot run.");

        // Linux reads /proc for sockets this process owns. Windows has no /proc, so it asks
        // netstat for the rows that carry this process id. Both give the same kind of row.
        IEnumerable<(string Source, SocketEndpoint Socket)> Sample()
        {
            if (!onLinux)
                return ReadWindowsOwnSockets().Select(socket => ("netstat", socket));

            var ownInodes = ReadOwnSocketInodes();
            return new[] { "/proc/net/tcp", "/proc/net/tcp6" }
                .SelectMany(path => ReadNonLoopbackSockets(path, ownInodes).Select(socket => (path, socket)))
                .ToList();
        }

        // The host (CI agent, IDE, database) may already hold loopback or
        // long-lived sockets; those were not opened by the flows. The sentinel
        // fails only on a non-loopback endpoint that appears during the run.
        var preExisting = Sample().Select(item => item.Socket.Remote).ToHashSet();

        var violations = new List<string>();
        using var cts = new CancellationTokenSource();
        var watchdog = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                // Sample every pass: a socket the flows open gets a new inode, so a set read once would never see it.
                foreach (var (source, socket) in Sample())
                    if (!preExisting.Contains(socket.Remote) || socket.State == "02")
                        violations.Add($"{source}: remote {socket.Remote} state {socket.State}");
                try { await Task.Delay(onLinux ? 25 : 150, cts.Token); }
                catch (TaskCanceledException) { }
            }
        });

        try
        {
            await RunMainFlowsAsync();
        }
        finally
        {
            await cts.CancelAsync();
            await Task.WhenAny(watchdog);
        }

        // Give the sampler a last chance to catch something that opened and closed.
        foreach (var (source, socket) in Sample())
            if (!preExisting.Contains(socket.Remote) || socket.State == "02")
                violations.Add($"{source}: remote {socket.Remote} state {socket.State}");

        Assert.True(violations.Count == 0,
            "A socket other than the local DB opened during the main flows: " + string.Join(", ", violations));
    }

    /// <summary>
    /// Windows rows from <c>netstat -ano -p tcp</c> that carry this process id, are
    /// ESTABLISHED or SYN_SENT and are not loopback. States use the /proc codes: 01 and 02.
    /// </summary>
    private static IEnumerable<SocketEndpoint> ReadWindowsOwnSockets()
    {
        var start = new System.Diagnostics.ProcessStartInfo("netstat", "-ano -p tcp")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("netstat did not start.");
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return ParseNetstat(text, Environment.ProcessId);
    }

    // Matches the English state words netstat prints; the GitHub Windows runners are English.
    private static IEnumerable<SocketEndpoint> ParseNetstat(string text, int processId)
    {
        foreach (var line in text.Split('\n'))
        {
            var columns = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length < 5 || columns[0] != "TCP" || columns[4].Trim() != processId.ToString())
                continue;
            var state = columns[3] switch { "ESTABLISHED" => "01", "SYN_SENT" => "02", _ => null };
            var remote = columns[2];
            if (state is null || remote.StartsWith("127.", StringComparison.Ordinal) || remote.StartsWith("[::1]", StringComparison.Ordinal))
                continue;
            yield return new SocketEndpoint(remote, state);
        }
    }

    /// <summary>The netstat reader keeps only this process's open, non-loopback rows.</summary>
    [Fact]
    public void Netstat_reader_keeps_only_own_open_non_loopback_rows()
    {
        const string text =
            "  TCP    127.0.0.1:5000   127.0.0.1:6000   ESTABLISHED   42\r\n" +
            "  TCP    10.0.0.5:5001    203.0.113.9:443  ESTABLISHED   42\r\n" +
            "  TCP    10.0.0.5:5002    203.0.113.9:443  SYN_SENT      42\r\n" +
            "  TCP    10.0.0.5:5003    203.0.113.9:443  ESTABLISHED   99\r\n" +
            "  TCP    0.0.0.0:135      0.0.0.0:0        LISTENING     42\r\n";

        var rows = ParseNetstat(text, 42).ToList();

        Assert.Equal(new[] { ("203.0.113.9:443", "01"), ("203.0.113.9:443", "02") },
            rows.Select(row => (row.Remote, row.State)).ToArray());
    }

    /// <summary>The main flows: draft an entry, post it, read balances, and log a gate denial.</summary>
    private static async Task RunMainFlowsAsync()
    {
        var store = new InMemoryLedgerStore();
        var clock = new FakeClock();
        var period = LedgerTestData.YearPeriod();
        store.AddPeriod(period);
        foreach (var account in LedgerTestData.FiveAccounts())
            store.AddAccount(account);

        var create = new CreateDraftEntry(store, clock, new TrueBalance.Tests.Pii.MaskingPiiMasker(), new DomainEventDispatcher(store));
        var post = new PostEntry(store, clock, new TrueBalance.Tests.Pii.MaskingPiiMasker(), new DomainEventDispatcher(store));
        var balances = new GetAccountBalances(store);
        var gateLog = new LedgerNetworkAttemptLog(store);

        var id = await create.HandleAsync(new CreateDraftEntryCommand(
            LedgerTestData.Day, "Fake Vendor 1 purchase", period.Id,
            new List<DraftPostingLine>
            {
                new(LedgerTestData.Expense().Id, 100m, null),
                new(LedgerTestData.Checking().Id, -100m, null)
            }, "local"));
        await post.HandleAsync(new PostEntryCommand(id, "local"));
        Assert.NotEmpty(await balances.HandleAsync());

        var gate = new Infrastructure.Networking.LocalNetworkGate(
            new Infrastructure.Networking.DisabledIntegrationSettings(), gateLog, clock);
        Assert.Null(await gate.TryOpenClientAsync(new Application.Networking.NetworkGateRequest("sample-adapter", "api.example.test")));
        Assert.Single(store.AuditRecords, r => r.EventType == "NetworkGateDenied");
        Assert.Single(store.AuditRecords, r => r.EventType == "EntryDrafted");
        Assert.Single(store.AuditRecords, r => r.EventType == "EntryPosted");
    }

    /// <summary>A remote endpoint observed in an active TCP state.</summary>
    private sealed record SocketEndpoint(string Remote, string State);

    /// <summary>tdd red first: the reader must return the RAW link target. ResolveLinkTarget(...).FullName
    /// prefixes the link's own directory, so it never matched the "socket:[" pattern.</summary>
    [Fact]
    public void Own_inode_reader_reads_the_raw_link_target()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tb-fd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.CreateSymbolicLink(Path.Combine(dir, "0"), "socket:[12345]");
            File.CreateSymbolicLink(Path.Combine(dir, "1"), "anon_inode:[not-a-socket]");

            var inodes = ReadOwnSocketInodes(dir);

            Assert.Contains("12345", inodes);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>BG-204: /proc writes IPv4 addresses in host byte order, so 127.0.0.1 is "0100007F", and
    /// /proc/net/tcp6 writes the IPv4-mapped form "0000000000000000FFFF00000100007F". Both are loopback and
    /// must never be counted as an outbound socket; they are the exact remotes the round 5 CI run reported.</summary>
    [Fact]
    public void Proc_rows_whose_remote_is_loopback_are_not_counted()
    {
        var path = Path.Combine(Path.GetTempPath(), "tb-proc-tcp-" + Guid.NewGuid().ToString("N"));
        File.WriteAllLines(path, new[]
        {
            "  sl  local_address rem_address   st tx_queue rx_queue tr tm->when retrnsmt   uid  timeout inode",
            "   0: 0100007F:9AF7 0100007F:E446 01 00000000:00000000 00:00000000 00000000  1000        0 12345 1",
            "   1: 0000000000000000FFFF00000100007F:9AF7 0000000000000000FFFF00000100007F:9AF7 02 00000000:00000000 00:00000000 00000000  1000        0 12346 1",
            "   2: 0100007F:9AF8 0A00050A:01BB 01 00000000:00000000 00:00000000 00000000  1000        0 12347 1",
        });
        try
        {
            var own = new HashSet<string> { "12345", "12346", "12347" };

            var offenders = ReadNonLoopbackSockets(path, own).ToList();

            Assert.Equal(new[] { ("0A00050A:01BB", "01") }, offenders.Select(o => (o.Remote, o.State)).ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>On Linux, a live loopback listener's socket inode must appear in the own-inode set.</summary>
    [LinuxFact]
    public void Own_inode_set_contains_a_live_listener_socket()
    {
        Assert.True(Directory.Exists(ProcFdRoot), ProcFdRoot + " must exist where /proc/net/tcp does.");

        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            var row = File.ReadLines("/proc/net/tcp")
                .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Where(c => c.Length > 9)
                .FirstOrDefault(c => c[1].EndsWith($":{port:X4}", StringComparison.Ordinal) && c[3] == "0A");
            Assert.NotNull(row); // the listener must have a LISTEN row
            Assert.Contains(row![9], ReadOwnSocketInodes());
        }
        finally
        {
            listener.Stop();
        }
    }

    private const string ProcFdRoot = "/proc/self/fd";

    /// <summary>The socket inodes this process owns, read from fd links like "socket:[12345]". The root is a parameter so the reader can be unit-tested with a synthetic fd directory.</summary>
    private static IReadOnlySet<string> ReadOwnSocketInodes(string fdRoot = ProcFdRoot)
    {
        var inodes = new HashSet<string>();
        foreach (var entry in Directory.EnumerateFileSystemEntries(fdRoot))
        {
            var target = TryReadLink(entry);
            // Format: "socket:[12345]". The inode is the digits inside the brackets.
            const string prefix = "socket:[";
            if (target is not null && target.StartsWith(prefix, StringComparison.Ordinal) && target.EndsWith("]", StringComparison.Ordinal))
                inodes.Add(target[prefix.Length..^1]);
        }

        return inodes;
    }

    /// <summary>Returns the RAW link target. ResolveLinkTarget(...).FullName prefixed the link's own directory ("/proc/self/fd/socket:[N]"), which never matched the socket pattern; FileInfo.LinkTarget returns "socket:[N]" as the kernel reports it.</summary>
    private static string? TryReadLink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Returns ESTABLISHED (01) or SYN_SENT (02) sockets that are not loopback and belong to this process.</summary>
    private static IEnumerable<SocketEndpoint> ReadNonLoopbackSockets(string path, IReadOnlySet<string> ownInodes)
    {
        try
        {
            if (!File.Exists(path))
                return Array.Empty<SocketEndpoint>();

            var offending = new List<SocketEndpoint>();
            foreach (var line in File.ReadLines(path).Skip(1))
            {
                var columns = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (columns.Length < 4)
                    continue;

                // Column layout: sl local_address rem_address st tx:rx tr retrnsmt uid timeout inode.
                // An empty own-inode set means this process owns no sockets at all, so nothing counts.
                var inode = columns.Length > 9 ? columns[9] : string.Empty;
                if (!ownInodes.Contains(inode))
                    continue;

                var remote = columns[2];
                var state = columns[3];
                if (state is not ("01" or "02"))
                    continue;
                if (IsLoopback(remote))
                    continue;

                offending.Add(new SocketEndpoint(remote, state));
            }

            return offending;
        }
        catch (IOException)
        {
            return Array.Empty<SocketEndpoint>();
        }
    }

    /// <summary>
    /// IPv4 remotes 127.x.x.x and the IPv6 loopback ::1 are the local address family.
    /// /proc prints the address in host byte order, so 127.0.0.1 is "0100007F" and the
    /// IPv4-mapped form is "0000000000000000FFFF00000100007F"; the first octet is therefore
    /// the LAST byte of the written hex, not the first. BG-204: reading it as a prefix made
    /// every in-process loopback socket (the test host of the fresh-launch tests) look outbound.
    /// </summary>
    private static bool IsLoopback(string remoteAddress)
    {
        var address = remoteAddress.Split(':')[0];
        if (address.Length == 32)
            return address == "00000000000000000000000000000001" // ::1
                || (address[..16] == "0000000000000000"           // ::ffff:a.b.c.d, the IPv4-mapped form
                    && address.Substring(16, 4).Equals("FFFF", StringComparison.OrdinalIgnoreCase)
                    && IsIpv4Loopback(address[^8..]));
        return address.Length == 8 && IsIpv4Loopback(address);
    }

    /// <summary>A /proc IPv4 address is written little-endian, so 127.0.0.1 is "0100007F" and the 127 is the last byte.</summary>
    private static bool IsIpv4Loopback(string littleEndianHex) =>
        littleEndianHex.EndsWith("7F", StringComparison.OrdinalIgnoreCase);
}
