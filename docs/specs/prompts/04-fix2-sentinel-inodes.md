# TrueBalance prompt 04-fix2: make the sentinel's own-socket filter actually work (PR 44)

Phase: P0 fix | Branch: `feat/ports-and-network-gate` (PR 44, existing) | Token cap: 15k | Estimate: 8k | Seats: main session on a cheaper model + 1 mid-tier reviewer
Depends on: PR 44 open at `d41ef5a` or later.

You are working in the TrueBalance repo on PR 44's branch. You run every command. One small fix, one commit, push to the same branch. Do not open a new PR. Change only `OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs`, PR 44's body and, if a cited line moves, `wiki/entities/network-gate.md`.

## Findings (architect review, 2026-11-26) [Tested]
1. **The inode set is always empty.** `TryReadLink` returns `File.ResolveLinkTarget(path, false)?.FullName`. For a `/proc/self/fd` socket link, `FullName` is `/proc/self/fd/socket:[12345]`, not `socket:[12345]`, so the `StartsWith("socket:[")` check never matches. `new FileInfo(path).LinkTarget` returns the raw `socket:[12345]`. [Tested: a .NET 8 console probe on Linux printed `full=/proc/self/fd/socket:[1325] raw=socket:[1325]`.] With an empty set the `ownInodes.Count != 0` guard turns the filter off, so the test still watches the whole machine. Fix 4 in PR 44's body does not hold yet.
2. **Once fixed, the sampler would miss new sockets.** The watchdog loop reuses `ownInodes`, read once before the flows. A socket the flows open gets a new inode, so it would be skipped. Only the final check re-reads the inodes, and it sees only sockets still open at the end.

## Change
1. `TryReadLink`: use `new FileInfo(path).LinkTarget` (keep the same exception handling).
2. Re-read this process's socket inodes on every sampling pass (inside the watchdog loop and in the pre-existing snapshot), not once.
3. Remove the `ownInodes.Count != 0 &&` shortcut: an empty set means this process has no sockets, so nothing counts. If `/proc/self/fd` cannot be read at all, fail the test with a clear message on Linux rather than silently falling back.
4. tdd: a real outside connection can't be made offline, so test the inode reader instead. Open a loopback `TcpListener` and assert that its socket inode appears in the set. Show it failing with the old `FullName` code, then passing.

## Gates (paste every output)
- The new test failing once with the old code, then passing.
- `dotnet test`: paste counts (was 71).
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git log -1 --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI green on PR 44.

## Git and report
Conventional Commit: `fix(test): read socket inodes correctly in the network sentinel`. No `Co-Authored-By` or AI trailer. No rebase, force push or `git merge`. Push to the same branch; PR 44 stays a draft. Correct item 4 under "Review fixes" in PR 44's body. Never merge.

Report (pstack:teach + i-have-adhd): line 1 is the new head SHA and CI result, then 2 bullets (one per finding), then the budget footer:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any number you cannot measure. Never name a vendor or model.
