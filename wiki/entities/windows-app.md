---
checked:
  OfflineCPA/src/Backend/Hosting/DesktopData.cs: 97219ff5c85bda842687f12380ca5eb4d08fe547
  OfflineCPA/src/Backend/Security/LaunchPage.cs: 6fa27a0f8a10eedb62c148690f1a5d44442a6732
  OfflineCPA/frontend/src/shared/api.ts: a96d56a0f079b9348b6ec5564b48d6af34f0f21d
  OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs: 69a9a580a08baf7aec2591a4022c2edc420f1c46
  OfflineCPA/src/Desktop/Core/SingleInstanceGate.cs: 565fb31ff3ef6fdbd68bafaa0702b7ac7570dcc7
  OfflineCPA/src/Desktop/Program.cs: cbb2a0eea10c5e3e73e7cc9b82131197b37fbde6
  OfflineCPA/src/Desktop/MainForm.cs: 6fd467b1c68acc5dc71ec413b7db49636a5e28c3
  docs/adr/0006-encrypted-sqlite-default-store.md: 43c41603a5cda401188f64be90788310c09f9ca8
  OfflineCPA/src/Desktop/Core/AppArgs.cs: 4a9e760f08cc09f4f4baff6e684d015158ad4113
  OfflineCPA/src/Infrastructure/Services/ContentFolder.cs: 8d823d76c69acb2e4f38ee8ea74c80c1091cb137
  docs/trust.md: 6c710db4ac4b92985f9fa35f4fec577acacddbb6
  OfflineCPA/src/Infrastructure/Backups/BackupPaths.cs: 9772b73253035f356879f7621ee9a39794b1a039
  OfflineCPA/tests/TrueBalance.Tests/Desktop/DesktopStoreTests.cs: 4fb02bfbd741996b1b430531af350e29ae491747
  OfflineCPA/frontend/src/shell/Shell.tsx: 788e7d435475a062c9d175819d301d595ea56943
  OfflineCPA/frontend/src/features/settings/SettingsScreen.tsx: 5247d0d9e33a0dedd2733b78c0097819c8321882
  OfflineCPA/src/Desktop/SelfTestRunner.cs: e69b94aba06fe12e4a28e604f9067e21b5c28410
  OfflineCPA/src/Desktop/Core/SelfTestChecks.cs: 28b993b5dc1ef4c3ea379c197b6b7f75d5d26627
  OfflineCPA/src/Desktop/AppHost.cs: fc5c05d76d55e20c17c7402964c51d78eea6497e
  .github/workflows/ci.yml: 640ae31f64809a2d1623d652f3c4fc1683afac71
  .github/workflows/release.yml: 8133e2a5c3242878515b605e65b5f69443897572
  OfflineCPA/src/Backend/Security/LaunchToken.cs: 4b321fb3e9fca2c1104820546941ed8d470b128e
  OfflineCPA/src/Desktop/Desktop.csproj: 415eb0ae4c01f81a40e871ca39a8c1c9005e48f9
  OfflineCPA/frontend/scripts/version.mjs: aa46f017be9806903d984e2a5db6e6852cb84740
  OfflineCPA/frontend/src/shared/version.ts: 8c85672e16473ac28ca501d171a4a8b0f4231c55
  .agent/scripts/check_release_workflow.py: 86333003ae9ef87f908ff06ada9a37529e338e8b
  OfflineCPA/src/Desktop/Core/SelfTestCleanup.cs: 4eb9b13fcc25d7ae0037b101a77e693e18ba43b9
---
# Windows app

`TrueBalance.exe` is the Windows app: one WinForms window with the WebView2 control showing the React screens, on top of the same backend Docker runs. It is the end-user front door; Docker stays the developer path (ADR 0011). [Inferred] The window code is new in `OfflineCPA/src/Desktop/` (`Desktop.csproj`: `net8.0-windows`, `UseWindowsForms`, assembly name `TrueBalance`), and is not on `main` yet; this page is re-checked at integration.

## One host, two front doors

Both doors start the same host: `BackendHost.Build(args, mode, dataFolder)` in `OfflineCPA/src/Backend/Hosting/BackendHost.cs` returns the built `WebApplication`; `HostMode.Server` is today's console server and `HostMode.Desktop` is the window. [Inferred] See [[backend-host]]. The built screens (`wwwroot/index.html`, copied from the frontend build) are served at `/` with the launch token injected (repo: OfflineCPA/src/Backend/Security/LaunchPage.cs#L1-L20), so the window opens `http://127.0.0.1:<port>/` and the shell sends the token on every call (repo: OfflineCPA/frontend/src/shared/api.ts#L1-L81). The lock is unchanged: loopback, Host check, Origin check (repo: OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs#L1-L123). See [[local-server-lock]].

## One instance, one window

A second start does not open a second app; it brings the first window forward. The bring-to-front handle is created before the server starts, so a start that lands while the window is still coming up is not lost, the signal is retried for three seconds, and the second copy keeps the right to hand over the foreground until the window reports that it has raised itself (repo: OfflineCPA/src/Desktop/Core/SingleInstanceGate.cs#L52-L130) (repo: OfflineCPA/src/Desktop/Program.cs#L44-L50) (repo: OfflineCPA/src/Desktop/MainForm.cs#L58-L112). The host starts on `127.0.0.1` port 0, the real port is read back, and one window titled "TrueBalance" opens with an "Opening your books…" splash until the page loads. Closing the window stops the host and waits for it, up to 10 seconds; if the host fails to start, a plain message names the log folder and the process exits with a non-zero code. [Inferred]

## Data folder

Everything the Desktop app writes goes under the data folder: the encrypted SQLite file `truebalance.db`, the vault folder, the fingerprint key and the log files (repo: docs/adr/0006-encrypted-sqlite-default-store.md#L10-L11). The folder is the per-user local application data folder; .NET documents `LocalApplicationData` as the current, non-roaming user's application data directory [Moderate 1/1: https://learn.microsoft.com/en-us/dotnet/api/system.environment.specialfolder]. Nothing is written next to the exe, and the folder is created on first start. `--data-folder <full path>` or `TRUEBALANCE_DATA_FOLDER` picks another folder; the argument wins, and a relative or unwritable folder stops the start with a plain message (repo: OfflineCPA/src/Desktop/Program.cs#L27-L40) (repo: OfflineCPA/src/Backend/Hosting/DesktopData.cs#L48-L81). See [[backend-host]]. The app unpacks its seed charts and tax maps from inside the exe into `<data folder>\content` at each start, so a copied exe has what it needs (repo: OfflineCPA/src/Desktop/Core/AppArgs.cs#L125-L195) (repo: OfflineCPA/src/Infrastructure/Services/ContentFolder.cs#L1-L11). The one thing it leaves outside the data folder is the single-file unpack of native libraries under `%TEMP%\.net\TrueBalance`, which the trust page tells the reader to delete (repo: docs/trust.md#L93-L98). [Tested] The input-folder watcher does not start in Desktop mode. Logs go to one rolling text file in `<data folder>\logs`, Warning and above, kept 7 days, through the same masking redaction provider as the console log (see [[pii-masking]]); a test proves a fake SSN, account number, file name and the launch token never reach that file. [Inferred]

Backups write into the backup folder the user picks plus `safety-copies/` and a `.restore` staging folder under the data folder; a restore swaps those files in place (repo: OfflineCPA/src/Infrastructure/Backups/BackupPaths.cs#L1-L131). See [[backups]].

## Lockdown

WebView2's user data folder lives under the data folder. Dev tools, the default context menu, zoom shortcuts outside 80 to 150 percent, password autofill, general autofill and the status bar are turned off. Navigation away from `http://127.0.0.1:<port>` is cancelled, new-window requests are cancelled, and a link the app marks as external is not opened at all. Downloads (reports, the CPA packet) are allowed: a `DownloadStarting` handler opens a `SaveFileDialog`, and cancelling the dialog cancels the download (repo: OfflineCPA/src/Desktop/MainForm.cs#L205-L228); `DesktopStoreTests.Downloads_ask_where_to_save` pins the handler (repo: OfflineCPA/tests/TrueBalance.Tests/Desktop/DesktopStoreTests.cs#L276-L281). [Inferred]

## The offline claim says only what is measured (BG-135)

The shell chip reads "Offline · books stay on this PC" (repo: OfflineCPA/frontend/src/shell/Shell.tsx#L127-L130). What that claim covers is stated, not implied: the app's own code is loopback-only, while the Microsoft WebView2 runtime that draws the window may send Microsoft its own diagnostic data — `docs/trust.md` says exactly this (repo: docs/trust.md#L64-L67), and the Settings network tab repeats it (repo: OfflineCPA/frontend/src/features/settings/SettingsScreen.tsx#L72-L72). `DesktopStoreTests.Reputation_checking_is_off_before_the_first_navigation` guards the settings order, so reputation checking is off before the first navigation (repo: OfflineCPA/tests/TrueBalance.Tests/Desktop/DesktopStoreTests.cs#L253-L267).

## Self-test

`TrueBalance.exe --self-test` starts the host with no window and a temporary data folder and runs the checks in `SelfTestChecks` over HTTP with a client the runner supplies (repo: OfflineCPA/src/Desktop/SelfTestRunner.cs#L1-L100) (repo: OfflineCPA/src/Desktop/Core/SelfTestChecks.cs#L1-L215). First the screens: `/` must be the real `index.html` (it has the app root element and the launch token meta, plus the security headers), and one script or style sheet it names under `/assets/` must load with status 200, a non-empty body and the right content type; if not, it fails with a message that says the screens may be missing from the exe. Then the vault status with the token (200) and without it (401). Any other failure prints only the exception type, since other exceptions can carry a path or address. Then a flow on fake data, one line printed per step: set up the books and the vault, lock (the books answer "Unlock the books first."), unlock, import a three-row CSV statement, post the three rows, and export the profit and loss as CSV and check the total. The export goes to `exports` inside the temporary folder, not to Documents, and the flow fails if the file lands anywhere else (repo: OfflineCPA/src/Desktop/Core/SelfTestChecks.cs#L168-L171). It stops, empties the SQLite connection pools (a pooled connection keeps the books file open), deletes the temporary folder and exits 0 or 1. If the delete fails it prints a warning with the folder name and keeps the exit code (repo: OfflineCPA/src/Desktop/Core/SelfTestCleanup.cs#L1-L38). A failure message names the step and the status code, never a body, a path or a secret. The one thing the flow cannot do through a route is create the accounting period, because no route does yet (backlog TD-013), so the host adds a 2026 period through `AppHost.AddPeriodAsync` (repo: OfflineCPA/src/Desktop/AppHost.cs#L51-L63). The Windows CI job runs it. The job also copies only `TrueBalance.exe` into a new empty folder under the runner's temp folder and runs the self-test from there, so the screens, the seed charts and the tax maps must come from inside the exe (repo: .github/workflows/ci.yml#L128-L144); the release job does the same (repo: .github/workflows/release.yml#L89-L105). The unit tests run the same checks against a fake client and, for the flow, a real Server-mode host (`SelfTestChecksTests`), and the desktop-host case is Windows only and shows as skipped elsewhere. [Tested] The 401-without-token and header checks reuse the guard's behaviour (repo: OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs#L1-L123); the token shape is `LaunchToken.Generate` (repo: OfflineCPA/src/Backend/Security/LaunchToken.cs#L1-L40).

## Publish

CI runs the whole backend suite (the Windows-only tests, such as the DPAPI and named-event ones, run only in this job), builds the frontend, restores from the lock files in locked mode, publishes with `dotnet publish OfflineCPA/src/Desktop -c Release --no-restore` (`Desktop.csproj` itself fixes win-x64, self-contained and single-file, so the locked restore and the publish see the same packages) (repo: OfflineCPA/src/Desktop/Desktop.csproj#L1-L30), runs the self-test, signs only when a signing secret is configured (the job summary says "unsigned" otherwise), and uploads `TrueBalance.exe` as an artifact kept 14 days. The job summary prints the exe's SHA-256 after signing, so it matches the uploaded file; the plain-words version for readers is (repo: docs/trust.md#L79-L91). [Inferred] The job lives in `.github/workflows/ci.yml`.

`THIRD-PARTY-LICENSES.txt`, `LICENSE` and `NOTICE` are copied beside the exe in the publish folder (repo: OfflineCPA/src/Desktop/Desktop.csproj#L52-L57) and the release workflow attaches them to the draft release and puts them in the zip (repo: .github/workflows/release.yml#L132-L163). `.agent/scripts/build_third_party_licenses.py` rewrites the license file from the packages; `LicenseFilesTests` fails when a locked package version is missing from it.

A tag that matches `v*` (for example `v1.2.3`) is the only trigger for a second workflow (repo: .github/workflows/release.yml#L7-L10). That job takes the version from the tag it ran for and writes no number of its own: a non-`vMAJOR.MINOR.PATCH` tag is refused by name, and `CHANGELOG.md` must have a non-empty section for it (repo: .github/workflows/release.yml#L31-L62). The build passes the tag through `TB_APP_VERSION`, the screens carry it as `__APP_VERSION__`, and Settings About reads it, so a `v1.0.0` tag gives 1.0.0 and a build from anywhere else says so instead of borrowing a release number (repo: OfflineCPA/frontend/scripts/version.mjs#L1-L49) (repo: OfflineCPA/frontend/src/shared/version.ts#L1-L8). It publishes the Windows exe, zips that exe, and writes a SHA-256 file for the exe and for the zip and one `SHA256SUMS` file that covers both (repo: .github/workflows/release.yml#L106-L119). It uploads the exe, the zip and the three hash files as an artifact (repo: .github/workflows/release.yml#L120-L129), then creates a draft GitHub release with the exe, the zip and `SHA256SUMS` attached and the changelog section as its notes (repo: .github/workflows/release.yml#L130-L136). Only that job has `contents: write`; the workflow default stays read-only (repo: .github/workflows/release.yml#L12-L13, #L19-L20). It does not push a commit and it does not publish the release or send it to a store. The text check fails when the tag filter, the checksum step, the `SHA256SUMS` file, the draft step, the changelog check, the copy-the-exe-alone step, an unpinned action, or a `dotnet restore` that is not locked is missing (repo: .agent/scripts/check_release_workflow.py#L62-L89).

## Change it safely

Keep one instance and one window, and keep the host on loopback; do not loosen the lockdown. Anything new the app saves must go under the data folder, never next to the exe. See [[backend-host]], [[local-server-lock]] and [[data-and-migrations]].
