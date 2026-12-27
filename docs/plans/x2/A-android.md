# X2 lane A: TrueBalance on Android (plan)

Status: plan only. No Android code, no SDK install, no licence accepted.

## Goal
One first slice on an emulator: open the built React screens, create encrypted books, unlock them, see Home, post one journal entry, and read a trial balance that is $0.00 off. No open port, no internet permission, and the Windows exe behaves exactly as before.

## Facts (2026-12-27)
- [Tested] From a folder pinned to SDK `10.0.405`, `dotnet workload list` shows `maui` 10.0.110. From the repo root (SDK 8.0.428) it shows only `aspire`. So `src/Mobile` needs its own `global.json`, and `dotnet` runs from there.
- [Tested] SDKs 8.0.428, 9.0.315, 10.0.405. AMD64 PC. No `adb`, no `ANDROID_HOME`, no Android SDK folder found. JDK 21 is at `C:\Program Files\Microsoft\jdk-21.0.11.10-hotspot`.
- [Tested] SQLite3MC 2.7.1 ships `libsqlite3mc.so` for android-arm64 and android-x64. Opening encrypted books on a device is not tested.
- [Tested] Android's `WebResourceRequest` offers method, headers, URL and three flags, and no body ([reference](https://developer.android.com/reference/android/webkit/WebResourceRequest)). Intercepting `fetch` cannot see POST bodies.
- [Inferred] Microsoft's HybridWebView page shows `InvokeDotNet` putting its arguments in a URL query string, in a script listed for .NET 9. What .NET 10 sends is not verified.
- [Inferred] `Backend` is an ASP.NET project, and there is no ASP.NET Core runtime for Android, so Mobile references `Application`, `Domain` and `Infrastructure` only. The spike confirms it.
- [Inferred] About 105 routes hold binding, checks and error mapping inside `Backend/Endpoints` and `Backend/Hosting`. In-process use means repeating that for each route we bridge.
- Passphrase unlock needs no DPAPI: off Windows, `FileBooksKeyStore` is used, and vault setup seals the books key with the vault key and deletes the raw file.

## Host
| Option | Verdict |
|---|---|
| `HybridWebView`, .NET in process | **Recommended.** Keeps the React screens, no port. |
| `BlazorWebView` | Adds Razor hosting that a React app does not need. |
| Native rewrite | Throws away screens that already fit 390px. |
| Loopback server in the app | Ruled out: no open port. |

The three-seat vote belongs to the orchestrator and has not happened yet.

## Bridge
| Approach | Verdict |
|---|---|
| 1. Raw messages with a request id: `{id, method, path, body}` in, `{id, status, body}` out | **Recommended.** Nothing travels in a URL, so a passphrase cannot end up in one. |
| 2. `InvokeDotNet` with the same envelope | Less code. Use it only if the .NET 10 script is shown to keep arguments out of URLs. |
| 3. Intercept `fetch` | Rejected: no request body. |

- Frontend: one transport interface inside `shared/api.ts`. Today's `fetch` plus token stays the default; the bridge is used only inside the app.
- .NET: a plain `net8.0` library holds the dispatcher (a small route table that calls the use cases), so it can be tested without a phone. Only the MAUI project is Android-specific.
- `Backend/Endpoints` stays untouched in this slice. Sharing one set of handlers between both hosts is a later slice.

The dispatcher must match the server: camelCase enums, `{error}` with the same status and masking, `AppDateParser` dates, the unlock throttle, the refusal after an unfinished restore, key re-wrap after setup and unlock, key drop on lock, one DI scope per call, and the ledger use cases that `BackendHost` registers by hand.

Routes for this slice (the build records the exact list from a real run): vault status, setup, unlock, lock; books settings and setup; ledger accounts, balances, periods, entries, post; trial balance (`/reports/trial-balance`); plus whatever Home and first boot call. The Ledger screen already posts manual entries, so no new screen is needed.

Not bridged yet: the raw `fetch` calls for upload, papers, backup download and purge originals.

## Files
| Path | What |
|---|---|
| `OfflineCPA/src/Mobile/global.json` | SDK 10.0.405 |
| `OfflineCPA/src/Mobile/Bridge/` | `net8.0` dispatcher |
| `OfflineCPA/src/Mobile/Bridge.Tests/` | dispatcher and parity tests |
| `OfflineCPA/src/Mobile/App/` | MAUI head, Android only, manifest, backup rules |
| `OfflineCPA/frontend/src/shared/api.ts` | transport seam, plus one test |

Nothing under `src/Mobile` joins `OfflineCPA.sln` or a CI glob in this run. So CI does not run the bridge tests; they are run by hand and the command goes in the PR.

## Security rules
- Release has no `INTERNET` permission. Check the merged APK, not the source manifest.
- `android:allowBackup="false"`, plus `dataExtractionRules` (cloud backup and device transfer) and `fullBackupContent`, all excluding everything.
- Books live in app-private storage. Vault setup must come before books setup, because until then the books key file is raw.
- The fingerprint key stays unwrapped in app-private storage (`ProtectKeyFile` false). Wrapping it with Android Keystore is a follow-up slice.
- The app sets its own CSP (the server middleware is not there). No request bodies or paths with data in logcat.

## Order
1. Owner answers the licence question below.
2. Spike: a Release APK without `INTERNET` loads the page and completes one bridge call. If it cannot, the host choice is reopened.
3. Dispatcher and parity tests, then the frontend seam.
4. Emulator run.

Emulator: x64, because the PC is x64. One try at an ARM64 image at most; `android-arm64` must still compile. This is a change from the run order's "ARM64 emulator".

## Test
- Parity: the same request through the Backend test host and the dispatcher gives the same status and JSON.
- Money path: from fresh books, post one entry through the dispatcher; trial balance is $0.00 off.
- Frontend: the default transport is unchanged (token header, `/api` base); the Home and Ledger tests stay green.
- Windows: existing backend and frontend tests pass; `git diff --exit-code -- "*packages.lock.json"` shows no changed existing lock file.

## Done check
Each step is recorded with its command, on a **Release** build (adapter modules and EF use reflection, and `HybridWebView` is off under full trimming):
1. APK permissions listed; no `INTERNET`.
2. App boots the React screens.
3. Books created, app closed, reopened, unlocked with the passphrase; a wrong one is refused.
4. Home shows.
5. One entry posted; trial balance $0.00 off.
6. `android-arm64` compiles.

## Risks
1. The WebView may behave differently without `INTERNET`, and the bridge carries the passphrase.
2. The dispatcher drifts from the server's route rules.
3. Release trimming breaks reflection (EF, adapter modules).

## Owner question
May the build accept the Android SDK licences, and may the SDK, system image and emulator go in `TrueBalance\.scratch\x2\android\` (several GB, git-ignored) instead of their default folders outside the repo?
