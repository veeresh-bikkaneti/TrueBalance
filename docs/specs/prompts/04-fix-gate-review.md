# TrueBalance prompt 04-fix: close four gaps in the network gate (PR 44)

Phase: P0 fix | Branch: `feat/ports-and-network-gate` (PR 44, existing) | Token cap: 30k | Estimate: 20k | Seats: main session on a cheaper model + 1 mid-tier reviewer
Depends on: PR 44 open at `025e7ce` or later.

You are working in the TrueBalance repo on PR 44's branch. You run every command. Small fixes, one commit, push to the same branch. Do not open a new PR. Read `wiki/entities/network-gate.md` first and update it with the fix.

## Findings (architect review, 2026-11-26) [Tested by reading the files at 025e7ce]
1. **Nested types skip the architecture check.** `Only_networking_modules_reference_http_or_sockets` in `tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs` drops every failing type whose name contains `+`. A nested class anywhere (for example `Infrastructure.Services.Foo+Leak`) can use `HttpClient` and the test still passes.
2. **Only two namespaces are blocked.** The same test checks `System.Net.Http` and `System.Net.Sockets`. Code can still go online through `System.Net.WebClient`, `System.Net.WebRequest` / `HttpWebRequest`, `System.Net.Dns`, `System.Net.WebSockets` or `System.Net.Mail`.
3. **The gate log commits other work.** `LedgerNetworkAttemptLog.AppendAsync` calls `ILedgerStore.SaveChangesAsync`, which saves the whole scoped `OfflineCPADbContext`. If an adapter asks the gate in the middle of a use case, the log write also commits that use case's unsaved ledger changes.
4. **The sentinel watches the whole machine.** `NetworkSentinelTests` reads every socket in `/proc/net/tcp{,6}`, so another process's connection during the run fails the test (flaky on dev machines and shared runners).

## Changes
1. In the architecture test, map a nested name to its outer type (the part before the first `+`) and apply the namespace allowance to that, instead of dropping it. Move the filter into a small helper and unit-test it: it keeps `Infrastructure.Services.Foo+Leak` and drops `Infrastructure.Networking.LocalNetworkGate+X`. tdd: show it failing first.
2. Extend the blocked list to `System.Net.Http`, `System.Net.Sockets`, `System.Net.WebSockets`, `System.Net.Mail`, `System.Net.WebClient`, `System.Net.WebRequest`, `System.Net.HttpWebRequest`, `System.Net.Dns`. Confirm from the NetArchTest 1.3.2 source or docs how `HaveDependencyOnAny` matches names (prefix or exact), cite it with a tag, and pick names that match.
3. Make the gate's log write independent of the caller's unit of work: resolve a fresh scope (`IServiceScopeFactory`) in an Infrastructure-side `INetworkAttemptLog` decorator, or give the log its own short-lived context, so it saves only its own row. Add a test: a use case with a pending, unsaved draft calls the gate; afterwards the gate row exists and the draft is still unsaved. Keep Application free of EF and ASP.NET Core references.
4. Limit the sentinel to this test process's sockets: collect socket inodes from `/proc/self/fd` (links like `socket:[12345]`) and only count `/proc/net/tcp{,6}` rows whose inode column matches. Keep the loopback allowance.

## Gates (paste every output)
- Each new or changed test shown failing once for the right reason, then passing.
- `dotnet build OfflineCPA/OfflineCPA.sln -c Release` and `dotnet test`: paste counts (was 65).
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git log -1 --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI green on PR 44.

## Git and report
Conventional Commit: `fix(networking): close gate test gaps and isolate the gate log`. No `Co-Authored-By` or AI trailer. No rebase, force push or `git merge`. Push to the same branch; PR 44 stays a draft. Add a "Review fixes" section to PR 44's body. Never merge.

Report (pstack:teach + i-have-adhd): line 1 is the new head SHA and CI result, then 4 bullets (one per finding), then the budget footer:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any number you cannot measure. Never name a vendor or model.
