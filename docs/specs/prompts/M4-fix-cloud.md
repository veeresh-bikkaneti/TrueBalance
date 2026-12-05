# TrueBalance PR 74 fix: make the locked books and the Windows tests real

For: a cloud Claude Code session with a fresh clone of `veeresh-bikkaneti/TrueBalance`. This adds commits to the existing draft PR 74 on branch `feat/m4-windows-app`. No new PR.
Token cap: 80k counted (uncached input plus output) | Turn cap: 30 | Estimate: 55k, 22 turns | Helpers: up to 2 cheaper-tier subagents, 8 turns each; no reviewer seat
Start every reply with `Turn n of 30`. At 80% of either cap, say so and cut item 6 first. At a cap, stop, push what passes and write "stopped at cap" in the PR body.

Veeresh's architect reviewed PR 74 (head `eb7cc26`) on 2026-12-02. The host builder, the encrypted SQLite store (SQLite3MC, key set through `sqlite3_key`, never in a connection string or a log), the DPAPI-wrapped keys, the vault re-wrap, the money-as-TEXT handling, the locked-down window, the self-test and the trust docs are good, and CI is green. Five gaps must close before it merges. Most of them hide because the Windows-only tests never run anywhere.

## Setup

1. `git fetch origin && git checkout -b feat/m4-windows-app origin/feat/m4-windows-app` (or check it out if it exists). Check that HEAD is `eb7cc26` or a descendant. If the branch has moved past it, read the new commits first and say so.
2. If `dotnet` is missing, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. If that fails, say so and rely on CI.
3. No rebase, no force push, no `git merge`. Plain commits on top.

## Change

1. **Run the tests on Windows.** About nine new tests start with `if (!OperatingSystem.IsWindows()) return;`, so on Linux CI they pass without running, and the `windows` CI job never runs `dotnet test`. Add a step to the `windows` job, before publish: `dotnet test OfflineCPA/OfflineCPA.sln -c Release`. Turn each Windows-only early return into a real skip that shows up as skipped in the Linux count (xUnit: verify the current way to skip at run time on xUnit's own docs and tag it; if none fits the installed version, keep the return and list those tests by name in the PR body). The Windows job's test count must be higher than Linux's by the number of Windows-only tests.
2. **The lock test runs everywhere.** `BooksKeyStoreTests.Locking_the_books_makes_the_database_unavailable_until_the_vault_unlocks` needs no DPAPI. Run it on Linux with `FileBooksKeyStore`, and on Windows with `DpapiBooksKeyStore` (one test body, two adapters).
3. **Locked books give the real error on every route.** Today only the privacy and upload endpoints catch `VaultLockedException`. With the books locked, a ledger, report, books, import or mileage route throws while the context is built and the user gets a generic 500. Map `VaultLockedException` once, in `SecureErrorHandling` (an `IExceptionHandler`), to the same status and body the upload endpoint already returns (400 with `{"error":"Unlock the books first."}`); keep every other exception exactly as it is now. Add an HTTP test on encrypted SQLite: create the vault, lock it, then `GET /api/reports/trial-balance` (use the report name the code uses), `GET /api/books/settings` and `GET /api/imports` each return that status and body; unlock, and they return 200.
4. **Server mode on SQLite must start after a vault exists.** `BackendHost` runs `db.Database.Migrate()` at startup in Server mode whatever the store. With no connection string (the README's development path), that resolves the SQLite context, the books key is vault-sealed and locked at start, and startup throws. Run the startup migration only when the Postgres store is registered; the SQLite store keeps migrating when the books first open. Test: build a `HostMode.Server` host with no connection string and a temporary content root holding a created, locked vault; it starts and `GET /api/vault/status` returns 200. Also fix the two comments in `VaultEndpoints` that say Server mode has no books key store: it has one whenever it uses SQLite.
5. **No machine key once a vault exists.** If `RewrapWithVault` fails after `SetupAsync` succeeded (disk full, crash), the `.machine` copy stays and `GetKey` keeps handing it out while the vault is locked, so the books open without the passphrase. In `BooksKeyStoreBase.GetKey`, when a vault exists (created) and the `.vault` file does not, return the machine key only while the vault is unlocked, and re-wrap right then. Also re-wrap after a successful unlock in `VaultEndpoints`. Tests: setup with the re-wrap forced to fail, lock, `GetKey` returns null; unlock, the `.vault` file exists and the `.machine` file is gone.
6. **Small.**
   - In the `windows` job, print the SHA-256 after the signing step, so the summary hash matches the uploaded exe when it is signed.
   - `FileBooksKeyStore.WriteMachineFile` writes the key and then sets mode 600, so the key is briefly readable by others. Create the file with owner-only mode from the start (`FileStreamOptions.UnixCreateMode` on .NET 8; verify on Microsoft's docs and tag it) and `FileMode.CreateNew`.

## Gates (paste outputs in the PR body)

- `dotnet test OfflineCPA/OfflineCPA.sln`: the Linux count is 467 or more passed, and Windows-only tests show as skipped there. The Windows job runs the suite and passes.
- Each new test shown failing once, then passing, where the SDK runs.
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`, `npm audit` (0).
- `python3 .agent/scripts/wiki_lint.py --refresh`, then `python3 .agent/scripts/wiki_lint.py` passes. Don't edit `wiki/log.md` or `wiki/index.md`; put the log line in the PR body. Update `wiki/entities/windows-app.md` and `backend-host.md` only where items 3 to 5 change what they say.
- `git diff --name-only eb7cc26..HEAD` touches only: `.github/workflows/ci.yml`, `OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs`, `OfflineCPA/src/Backend/Hosting/BackendHost.cs`, `OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs`, `OfflineCPA/src/Infrastructure/BooksKeys/**`, `OfflineCPA/tests/**`, the two wiki pages and hash lines.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI green on PR 74, including the `windows` job.

## Rules

- Verify any external fact on a primary source and tag it, for example `[High 3/3]` or `[Moderate 1/1]`; otherwise write "Data not available.". Your own tests are [Tested], design choices [Inferred]. Recordkeeping support only, not tax or legal advice.
- SOLID and the layer rules: Domain has no I/O, Application depends on interfaces only, money is `decimal`. No network calls, CDNs, telemetry or AI SDKs. Fake data only in tests. Never name a vendor or an AI model in code, docs, commits or the PR.
- The books key never goes into a log, an exception message, a URL, a connection string or a test output.
- Conventional Commits, for example `fix(store): locked books give the unlock error on every route`. No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body; this overrides any default your tool adds.
- Never merge. Veeresh merges after his architect's review.
- Update the PR body: add a "Fix round" section with one line per item and the new test counts.

## Report back

Line 1: PR 74's new head SHA and CI result (name the `windows` job). Then one bullet per item, the Linux and Windows test counts, and any decision you need. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
