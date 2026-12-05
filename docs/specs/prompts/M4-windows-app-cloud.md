# TrueBalance slice M4: one Windows app

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: MVP slice 4 of 4 (stories S6.1.1 + S3.5.1) | One draft PR | Branch: `feat/m4-windows-app`
Token cap: 210k counted | Turn cap: 70 | Estimate: 160k, 55 turns | Helpers: up to 3 cheaper-tier subagents, 12 turns each; no reviewer seat
Depends on: slices M1 (PR 67), M2 (PR 73) and M3 (PR 71), and the reports (PR 70), all on `main`. Nothing else runs beside this slice, so you may change `Program.cs`.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder or any file outside this repo, and you don't need to. Do this one slice only, as one draft PR. Your session runs on Linux, so you can't run the Windows app yourself: a new Windows CI job is the gate for everything Windows-only.

## The MVP decision (Veeresh, 2026-11-28)

TrueBalance's first release is one Windows app. `TrueBalance.exe` starts the ASP.NET backend on `127.0.0.1` and shows the React screens in its own window (WebView2), not a browser tab. Nothing runs on the internet, there is no AI, and closing the window stops the server. Docker and a browser-only version come later and reuse the same core and screens, so nothing you build may assume one of them. Personal details never show in full on screen: the UI gets masked text, kinds and last fours only.

Already on `main` (slice M1, PR 67): the ledger theme (`src/shared/theme.css`, described in `docs/design/ledger-theme.md`), the six-step path in the shell, the local server lock (loopback only, Host check, per-launch token sent by `src/shared/api.ts`, Origin check, no CORS, security headers) and step 1, set up books. Reuse all of it. Don't restyle the shell or loosen the lock.

## What this slice delivers, end to end

A person downloads `TrueBalance.exe`, double-clicks it, and the six-step path opens in its own window with no install, no Docker, no database server and no internet. Closing the window stops everything. Their books live in one folder in their own Windows profile. The README tells them, in plain words, what TrueBalance does with their data and how to check it.

## Decisions already made (don't reopen them)

- **Store.** The app's default store becomes one SQLite file, **encrypted as a whole** with SQLite3 Multiple Ciphers through the NuGet package `SQLite3MC.PCLRaw.bundle` 2.7.1 (MIT licence, published 2026-11-15 by the cipher's own author, not deprecated [Moderate 1/1, nuget.org registration data, checked 2026-12-02]), used with `Microsoft.EntityFrameworkCore.Sqlite.Core` (not the plain `...Sqlite` package, which brings an unencrypted SQLite). Use the library's default cipher unless its own docs say another is stronger for this use; tag what you choose. The older free SQLCipher bundle (`SQLitePCLRaw.bundle_e_sqlcipher`) is marked "Legacy" on NuGet: don't use it. Postgres stays as an option for Docker, chosen only when `ConnectionStrings:DefaultConnection` is set.
- **Books key.** A random 32-byte books key opens the file. Before a vault exists (step 1 runs before step 2), the key is protected with Windows DPAPI for the current user. When the vault is created in step 2, the key is re-wrapped with the vault's data key and the DPAPI copy is deleted, so from then on locking TrueBalance closes and locks the books, and unlocking opens them. The key never goes into a log, a URL, a config file or a connection string that is logged.
- **Masking key.** The fingerprint key that tokenizes tax IDs and account numbers stops being a plain file in Desktop mode: it is protected with Windows DPAPI for the current user, so a copied data folder can't be used to work tokens back into numbers. Server mode (Docker and development) keeps today's file. A test proves the Desktop key file on disk is not the raw key.
- **Window.** WinForms plus the WebView2 control, `net8.0-windows`, in a new `OfflineCPA/src/Desktop` project. WebView2's runtime is assumed present on Windows 10 and 11; verify that claim on a primary source and tag it, or write "Data not available." If it's missing at start, show a plain message box saying so and exit; never download it.
- **Data folder.** `%LOCALAPPDATA%\TrueBalance`, holding the SQLite file, the vault folder and the fingerprint key. Nothing is written next to the exe.
- **Why.** A copied data folder, a lost laptop or a stray backup must not expose amounts, payees or the means to reverse masked numbers. Veeresh asked for it to be built right the first time.
- **Signing.** The CI job signs the exe only when a signing secret is configured; otherwise it builds unsigned and says so in the job summary. Never commit a certificate, password or key.

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise run `git checkout -b feat/m4-windows-app origin/main`.
2. Check the precondition, and stop and report without changing anything if it fails: `OfflineCPA/src/Backend/Endpoints/PrivacyEndpoints.cs`, `OfflineCPA/src/Backend/Endpoints/VendorEndpoints.cs` and `OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs` exist on `origin/main` (slices M2 and M3 and the reports merged).
3. Tools: `node --version` 20 or later and `python3` present. `dotnet --version` should be 8.x. If it's missing, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. In earlier cloud sessions this download failed (exit 56). If it fails, don't look for another way: CI is then the backend gate, and you show test-first for the backend by pushing a commit with the new tests first, letting CI show them failing, then pushing the code (paste both CI result lines).
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

The wiki is the map: `wiki/index.md`, `wiki/entities/backend-host.md`, `wiki/entities/local-server-lock.md`, `wiki/entities/data-and-migrations.md`, `wiki/entities/uploads.md`, `wiki/entities/frontend-shell.md`, and `docs/adr/0006-encrypted-sqlite-default-store.md`, `docs/adr/0011-local-modular-monolith.md`. Then only these, for shapes: `OfflineCPA/src/Backend/Program.cs`, `OfflineCPA/src/Backend/Security/*.cs`, `OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs`, `OfflineCPA/src/Infrastructure/Data/ImportConfigurations.cs`, `OfflineCPA/src/Infrastructure/Options/*.cs`, `.github/workflows/ci.yml`, `README.md`. Never read a file twice in this session unless it changed.

## You own

- New `OfflineCPA/src/Desktop/**` (the Windows app) and its entry in `OfflineCPA/OfflineCPA.sln`.
- `OfflineCPA/src/Backend/Program.cs` and a new `OfflineCPA/src/Backend/Hosting/**` (the host builder both the console server and the Windows app call), `appsettings*.json`, `Backend.csproj`.
- Store selection: new `OfflineCPA/src/Infrastructure/Data/Sqlite/**` (a SQLite context, its own migrations and its column-type overrides), `Infrastructure.csproj`. Don't change the Postgres migrations.
- Keys: a new `IBooksKeyStore` in `OfflineCPA/src/Application`, its Windows and test adapters in `OfflineCPA/src/Infrastructure`, the Desktop wiring of the fingerprint key store, and only the lines of the vault code that re-wrap the books key when the vault is created and drop it on lock.
- `.github/workflows/ci.yml` (a new Windows job; leave the three existing jobs as they are), `README.md`, a new `docs/trust.md`, an update to ADR 0006 naming the library, the cipher and the key handling, new `wiki/entities/windows-app.md`, the sentences about your change in `backend-host.md`, `data-and-migrations.md` and `local-server-lock.md`, and hash lines.
- Tests for all of it. Don't touch `OfflineCPA/frontend/src/**` except to read it; if a screen needs a change to work in the window, stop and report it instead.

## Change

### Part A: one host, two front doors (S6.1.1)

1. **Host builder.** Move the body of `Program.cs` into `Backend/Hosting/BackendHost.cs`: `BackendHost.Build(string[] args, HostMode mode, string? dataFolder)` returns the built `WebApplication`. `HostMode.Server` is today's console server (Docker and development, unchanged behaviour). `HostMode.Desktop` is the Windows app. `Program.cs` shrinks to calling it with `HostMode.Server` and running. Keep every middleware, its order and the PII log filter exactly as they are.
2. **Serve the screens.** In both modes, when a built `wwwroot/index.html` exists (copied from `OfflineCPA/frontend/dist` at publish), serve it at `/` and for every non-`/api` path the shell routes to, with the launch token injected by the existing `LaunchPage.InjectToken`, and `Cache-Control: no-store` on the page. Serve the hashed assets as static files with the same security headers. No directory listing. Requests outside `/api` and the built files get 404.
3. **Data folder.** In `HostMode.Desktop`, every path (SQLite file, uploads vault folder, fingerprint key) resolves under the data folder, created on first start with access for the current user only (verify how to set that ACL in .NET on a primary source and tag it). The input-folder watcher (`LocalFileProcessorService`) does not start in Desktop mode; step 3 replaces it.
4. **Logs.** Desktop mode writes no console. Logs go to one rolling text file in `<data folder>\logs`, through the same PII redaction provider, at Warning and above, kept for 7 days. A test proves a fake SSN, account number, file name and the launch token never reach that file.

### Part B: the encrypted SQLite store (S6.1.1)

5. **Pick the store.** `ConnectionStrings:DefaultConnection` set means Postgres, as today. Otherwise the encrypted SQLite file at `<data folder>\truebalance.db` (Server mode with no connection string uses `data/truebalance.db` under the content root). Register it in one place, so nothing else knows which store it got.
6. **Books key port.** Add `IBooksKeyStore` in Application (get the key, re-wrap on vault creation, forget on lock) with a Windows adapter (DPAPI, then vault-wrapped) and a test adapter. Verify the DPAPI API and its scope on a primary source and tag it. In Server mode on Linux, where DPAPI doesn't exist, the key file is protected with owner-only file permissions and the vault re-wrap still applies; say so in the wiki.
7. **Open, lock, unlock.** The connection is opened with the key only when it is available. While the books are locked, every route that needs the database returns the existing "Unlock the books first." error, and `GET /api/vault/status` keeps working. Locking disposes every open connection and clears the connection pool. Migrations run when the books first open, not at process start. In Desktop mode, when a vault exists and is locked, the window opens on step 2's route (if that needs a change under `frontend/src`, stop and report it instead).
8. **SQLite context and migrations.** Add `SqliteOfflineCPADbContext : OfflineCPADbContext` with its own migrations folder (`Infrastructure/Data/Sqlite/Migrations`) and one initial migration generated with `dotnet ef`. Set `temp_store` to memory; verify on the library's docs that its journal and WAL files are encrypted too, and tag it.
9. **Money stays exact.** The model sets `numeric(18,2)` and `numeric(10,1)` column types. In SQLite a NUMERIC column can turn a decimal into a floating-point REAL; verify that on SQLite's own "Datatypes" page and tag it. In the SQLite context, store these as TEXT, as EF Core does by default for `decimal`. Any query that sums, orders or compares a `decimal` in SQL must still work on SQLite (EF Core's SQLite provider has limits here; verify on its docs and tag): move such math into memory in the store adapter where needed, never into the Domain.
10. **Prove it.** Run the whole existing backend suite against encrypted SQLite as well as the in-memory provider where tests use a real database, and add: money round-trip (`0.10 + 0.20 == 0.30`, `12345678901234.56`); a posted entry's balances on SQLite; opening the file with the wrong key or with a plain SQLite connection fails; after a full statement import of fake data, the `.db` bytes hold no fake SSN, account number, phone, email, street, memo text or amount string; locking makes a database route return "Unlock the books first." and unlocking brings it back; creating the vault removes the DPAPI-wrapped key.

### Part C: the Windows app (S6.1.1)

11. **Project.** `OfflineCPA/src/Desktop/Desktop.csproj`: `net8.0-windows`, `UseWindowsForms`, `EnableWindowsTargeting` so the solution still builds on Linux CI, `AssemblyName` `TrueBalance`, an app icon from the ledger theme's colours (simple, made in-repo; no downloaded art). It references Backend and the WebView2 package (verify the package's licence on its own page and tag it).
12. **Start.** One instance only (a second start brings the first window forward). Start the host in `HostMode.Desktop` on `127.0.0.1` port 0, read the real port back, then open one window titled "TrueBalance" at `http://127.0.0.1:<port>/`. Show a plain "Opening your books…" splash until the page loads.
13. **Lock the window down.** WebView2's user data folder lives under the data folder. Turn off dev tools, the default context menu, zoom shortcuts outside 80 to 150 percent, password autofill and general autofill, and the status bar. Any navigation away from `http://127.0.0.1:<port>` is cancelled; a link the app itself marks as external is not opened at all in this slice. New-window requests are cancelled. Downloads (reports, the CPA packet) are allowed and go through the Windows save dialog.
14. **Stop.** Closing the window stops the host and waits for it, up to 10 seconds. If the host fails to start, show a plain message with the log folder path and exit with a non-zero code.
15. **Self-test.** `TrueBalance.exe --self-test` starts the host with no window and a temporary data folder, fetches `/` and checks the token meta and the security headers, calls `GET /api/vault/status` with the token (expects 200) and without it (expects 401), stops, deletes the temporary folder, and exits 0 or 1. The Windows CI job runs it.
16. **Publish.** `dotnet publish OfflineCPA/src/Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true` after `npm ci && npm run build` in the frontend, copying `dist` into the app's `wwwroot`. Verify whether WebView2's native loader works in a single-file publish on a primary source and tag it; if it needs `IncludeNativeLibrariesForSelfExtract`, set it.

### Part D: CI (S6.1.1)

17. **Windows job.** Add a `windows` job on `windows-latest`: build the frontend, publish the exe, run `--self-test`, sign only when the signing secret exists (job summary says "unsigned" otherwise), and upload `TrueBalance.exe` as a workflow artifact kept 14 days. Pin each action to the major version the existing jobs already use. No other new external action.

### Part E: the trust statement (S3.5.1)

18. **`docs/trust.md`** and a short section at the top of `README.md`, plain words, for a non-technical reader: what TrueBalance does offline, where the data folder is, that the books file is encrypted and opens only with their passphrase once it is set, what is masked, tokenized or sealed, that nothing goes to the internet and there is no AI or telemetry, that losing the passphrase and recovery code means losing the books, that an unsigned exe makes Windows show a SmartScreen warning and how to check the download (the CI artifact's SHA-256, printed in the job summary), and how to remove everything (delete the data folder). Recordkeeping support only, not tax or legal advice. Every factual claim about Windows or a library is verified and tagged; claims about TrueBalance point to the code or a test.
19. **README.** Replace "Running the prototype" with three short paths: the Windows app (download from the CI artifact for now), Docker (unchanged), and development. Keep "Contributing".

## Swarm slices (for helper subagents)

- Helper 1: Part B (books key port and adapters, encrypted SQLite context, migrations, column types, store selection) and its tests.
- Helper 2: Part C items 11 to 15 (`Desktop/**`) and the `--self-test` path.
- Helper 3: Part E (`docs/trust.md`, README, the ADR 0006 update, wiki page).
- The main session does Part A first (the host builder, serving the screens, data folder, logs), agrees `BackendHost.Build`'s signature with Helpers 1 and 2 in `pstack:sharpen`, then integrates, writes the CI job (Part D) and runs every gate.

## Tests first: each failing once, then passing

- With no connection string, the host picks encrypted SQLite; with one, Postgres (check the registered provider, not a live server).
- Money round-trips exactly on SQLite; a posted entry's balances match on SQLite and in memory; the whole backend suite passes on SQLite.
- The wrong key or a plain SQLite connection can't open the file; after an import of fake data, the `.db` bytes hold no fake PII, memo text or amount string.
- Lock closes the books and unlock reopens them; creating the vault removes the DPAPI-wrapped books key; the Desktop masking key on disk is not the raw key.
- `/` returns the page with a `tb-token` meta, `no-store` and the CSP; `/assets/<file>` returns the asset with the headers; `/api/...` still needs the token; an unknown non-API path the shell doesn't route to gets 404, not the page.
- Desktop mode puts every path under the data folder and does not start the input-folder watcher.
- The log file holds no fake SSN, account number, file name or launch token.
- `--self-test` passes on the Windows CI job (paste its log lines).
- Navigation guard: a pure function that decides allow or cancel for a URL is unit-tested for the app origin, another port, another host, `file:`, `data:` and `javascript:`.

## Frontend rules

- A screen is one folder, `src/features/<name>/`, with a `route.tsx` that exports `step` and `label` so the shell puts it on the path. Call the backend only through `src/shared/api.ts`; a feature may have its own `api.ts` that wraps it.
- Use the theme's classes and tokens only; no new colours or fonts. Follow `docs/design/ledger-theme.md`.
- Plain words on screen, labels on every field, keyboard reachable, errors next to the field that caused them, `prefers-reduced-motion` honoured. Show tax IDs and account numbers only as their last four.
- Nothing secret or personal goes into the URL, `localStorage`, `sessionStorage`, logs or the console.

## How to run this (Veeresh's rules)

- Work in these steps, writing one checkpoint line at the end of each: step, turns used, files read, and the usage your tool shows (or "Data not available."). If pstack skills are installed in this session, use them by these names; if not, do each step inline and say so once.
  1. `pstack:sharpen`: restate the slice, the owned files, the helper split and the gates in ten lines or fewer, and agree the interfaces.
  2. `pstack:swarm`: start the helpers as subagents on the cheaper model tier, at most 3, each with a 12-turn cap. Give each helper only its file list, the agreed interfaces and the tests it must make pass, never the wiki or the whole repo.
  3. `pstack:ralph`: integrate and iterate until the gates pass, at most 3 rounds.
  4. `pstack:correct`: fix what the gates found, then rerun only the narrow regression.
  5. `pstack:architect`: check the diff against SOLID, the layer rules, the import boundaries and "You own".
  6. tdd throughout (failing test first), then unslop the PR body, docs and comments.
- No reviewer seat: Veeresh's architect reviews the draft PR. Don't spend turns on a review pass of your own beyond step 5.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. New routes go in an `IEndpointModule`; new adapters register through their own `IAdapterModule` in their own folder. In this slice only, `Program.cs` changes as Part A says. No network calls, CDNs, telemetry or AI SDKs in the app. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or an AI model in code, docs, commits or the PR.

## Budget gate (the turn cap is the one you can count)

- Caps: 210k counted tokens (uncached input plus output) and 70 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 160k, 55 turns.
- Start every reply with `Turn n of 70`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, dropping first: the splash screen, then the zoom limits, then the log file's 7-day clean-up (keep the redaction test).
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (standard, API behaviour, browser or WebView2 support, library version or date, licence, tax rule) against a primary source before you write it. Copies of one origin count as one source.
- Tag each inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Recordkeeping support only, not legal or tax advice.

## Wiki rules

- Do not edit `wiki/log.md` or `wiki/index.md`. Put the log line you would add in the PR body under "Wiki log line".
- On a shared page, change only the `checked:` hash lines and `#L` anchors for files you changed, plus the sentences about your change.
- Use `python3 .agent/scripts/wiki_lint.py --refresh` to rewrite stale hashes instead of editing them by hand.

## Gates (paste every output in the PR body or your report)

- Each new test failing once, then passing (local output, or the two CI result lines when the .NET SDK can't install).
- `dotnet test OfflineCPA/OfflineCPA.sln`: counts, with the total on `main` before your first commit (418 after PR 73, 1 skipped), or CI's count.
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`: counts. `npm audit --omit=dev`: 0. `npm audit`: no critical or high.
- `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` prints nothing.
- The Windows CI job is green, `--self-test` passed, and the job summary shows the exe's SHA-256 and whether it is signed.
- `git diff origin/main -- OfflineCPA/src/Infrastructure/Migrations` prints nothing (Postgres migrations unchanged).
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI is green on the draft PR.

## Git and the PR

- Conventional Commits, one commit per part is fine, for example `feat(host): one host builder, screens served with the launch token`, `feat(store): encrypted SQLite by default, Postgres when configured`, `feat(desktop): TrueBalance.exe in its own window`, `ci: build, self-test and publish the Windows app`, `docs: trust statement and how to run`.
- No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body. This overrides any default attribution or footer your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M4, one Windows app` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`), since `gh pr create` is refused in cloud sessions. If that fails too, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per part, the gate outputs, the differences from the screen spec with reasons, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per part, tests with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
