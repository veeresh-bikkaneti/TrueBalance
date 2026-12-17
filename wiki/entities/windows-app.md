---
checked:
  OfflineCPA/src/Backend/Security/LaunchPage.cs: 6fa27a0f8a10eedb62c148690f1a5d44442a6732
  OfflineCPA/frontend/src/shared/api.ts: 69a8d45d86ff16b75213b9ccf29026ed94ec90a5
  OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs: 69a9a580a08baf7aec2591a4022c2edc420f1c46
  docs/adr/0006-encrypted-sqlite-default-store.md: 43c41603a5cda401188f64be90788310c09f9ca8
  OfflineCPA/src/Infrastructure/Backups/BackupPaths.cs: 9772b73253035f356879f7621ee9a39794b1a039
  OfflineCPA/src/Backend/Security/LaunchToken.cs: 4b321fb3e9fca2c1104820546941ed8d470b128e
  docs/trust.md: ef969164a6d6008c16d08a39042b7194efa5db50
  .github/workflows/release.yml: 57f29ff4ffb11cc170d0365f69bf67d1723ac995
  .github/workflows/ci.yml: 575eef08b4591d2c236edd17f669cd2423de1207
  .agent/scripts/check_release_workflow.py: 87235688e9d249f357f46f135a14f2c46600dd52
---
# Windows app

`TrueBalance.exe` is the Windows app: one WinForms window with the WebView2 control showing the React screens, on top of the same backend Docker runs. It is the end-user front door; Docker stays the developer path (ADR 0011). [Inferred] The window code is new in `OfflineCPA/src/Desktop/` (`Desktop.csproj`: `net8.0-windows`, `UseWindowsForms`, assembly name `TrueBalance`), and is not on `main` yet; this page is re-checked at integration.

## One host, two front doors

Both doors start the same host: `BackendHost.Build(args, mode, dataFolder)` in `OfflineCPA/src/Backend/Hosting/BackendHost.cs` returns the built `WebApplication`; `HostMode.Server` is today's console server and `HostMode.Desktop` is the window. [Inferred] See [[backend-host]]. The built screens (`wwwroot/index.html`, copied from the frontend build) are served at `/` with the launch token injected (repo: OfflineCPA/src/Backend/Security/LaunchPage.cs#L1-L20), so the window opens `http://127.0.0.1:<port>/` and the shell sends the token on every call (repo: OfflineCPA/frontend/src/shared/api.ts#L1-L57). The lock is unchanged: loopback, Host check, Origin check (repo: OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs#L1-L123). See [[local-server-lock]].

## One instance, one window

A second start does not open a second app; it brings the first window forward. The host starts on `127.0.0.1` port 0, the real port is read back, and one window titled "TrueBalance" opens with an "Opening your books…" splash until the page loads. Closing the window stops the host and waits for it, up to 10 seconds; if the host fails to start, a plain message names the log folder and the process exits with a non-zero code. [Inferred]

## Data folder

Everything the Desktop app writes goes under the data folder: the encrypted SQLite file `truebalance.db`, the vault folder, the fingerprint key and the log files (repo: docs/adr/0006-encrypted-sqlite-default-store.md#L10-L11). The folder is the per-user local application data folder; .NET documents `LocalApplicationData` as the current, non-roaming user's application data directory [Moderate 1/1: https://learn.microsoft.com/en-us/dotnet/api/system.environment.specialfolder]. Nothing is written next to the exe, and the folder is created on first start. The input-folder watcher does not start in Desktop mode. Logs go to one rolling text file in `<data folder>\logs`, Warning and above, kept 7 days, through the same masking redaction provider as the console log (see [[pii-masking]]); a test proves a fake SSN, account number, file name and the launch token never reach that file. [Inferred]

Backups write into the backup folder the user picks plus `safety-copies/` and a `.restore` staging folder under the data folder; a restore swaps those files in place (repo: OfflineCPA/src/Infrastructure/Backups/BackupPaths.cs#L1-L131). See [[backups]].

## Lockdown

WebView2's user data folder lives under the data folder. Dev tools, the default context menu, zoom shortcuts outside 80 to 150 percent, password autofill, general autofill and the status bar are turned off. Navigation away from `http://127.0.0.1:<port>` is cancelled, new-window requests are cancelled, and a link the app marks as external is not opened at all. Downloads (reports, the CPA packet) are allowed and go through the Windows save dialog. [Inferred]

## Self-test

`TrueBalance.exe --self-test` starts the host with no window and a temporary data folder, fetches `/` and checks the token meta and the security headers, calls `GET /api/vault/status` with the token (expects 200) and without it (expects 401), stops, deletes the temporary folder and exits 0 or 1. The Windows CI job runs it. The job also copies only `TrueBalance.exe` into a new empty folder under the runner's temp folder and runs the self-test from there, so the screens must come from inside the exe (repo: .github/workflows/ci.yml#L109-L125); the release job does the same (repo: .github/workflows/release.yml#L59-L75). [Inferred] The 401-without-token and header checks reuse the guard's behaviour (repo: OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs#L1-L123); the token shape is `LaunchToken.Generate` (repo: OfflineCPA/src/Backend/Security/LaunchToken.cs#L1-L40).

## Publish

CI runs the whole backend suite (the Windows-only tests, such as the DPAPI and named-event ones, run only in this job), builds the frontend, publishes with `dotnet publish OfflineCPA/src/Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`, runs the self-test, signs only when a signing secret is configured (the job summary says "unsigned" otherwise), and uploads `TrueBalance.exe` as an artifact kept 14 days. The job summary prints the exe's SHA-256 after signing, so it matches the uploaded file; the plain-words version for readers is (repo: docs/trust.md#L50-L60). [Inferred] The job lives in `.github/workflows/ci.yml`.

A tag that matches `v*` (for example `v1.2.3`) is the only trigger for a second workflow (repo: .github/workflows/release.yml#L7-L10). That job reads the version field from `OfflineCPA/frontend/package.json` and does not write the number into the workflow (repo: .github/workflows/release.yml#L31-L39). Before the build it checks that the tag is `v` plus that version and that `CHANGELOG.md` has a non-empty section for it, and it fails if not (repo: .github/workflows/release.yml#L40-L62). It publishes the Windows exe, zips that exe, and writes a SHA-256 file for the exe and for the zip and one `SHA256SUMS` file that covers both (repo: .github/workflows/release.yml#L103-L116). It uploads the exe, the zip and the three hash files as an artifact (repo: .github/workflows/release.yml#L117-L126), then creates a draft GitHub release with the exe, the zip and `SHA256SUMS` attached and the changelog section as its notes (repo: .github/workflows/release.yml#L127-L133). Only that job has `contents: write`; the workflow default stays read-only (repo: .github/workflows/release.yml#L12-L13, #L19-L20). It does not push a commit and it does not publish the release or send it to a store. The text check fails when the tag filter, the checksum step, the `SHA256SUMS` file, the draft step, the changelog check, the copy-the-exe-alone step, or an unpinned action is missing (repo: .agent/scripts/check_release_workflow.py#L50-L73).

## Change it safely

Keep one instance and one window, and keep the host on loopback; do not loosen the lockdown. Anything new the app saves must go under the data folder, never next to the exe. See [[backend-host]], [[local-server-lock]] and [[data-and-migrations]].
