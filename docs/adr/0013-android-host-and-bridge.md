# ADR 0013: Android runs the .NET core in process, behind a message bridge

- Status: Proposed (2026-12-27). The owner accepts it by merging.

## Context
TrueBalance on Windows is a loopback server plus React in WebView2. On a phone we want the same screens and rules, with no open port and no INTERNET permission. Android has no ASP.NET Core runtime [Inferred], and `WebResourceRequest` carries no request body, so intercepting `fetch` cannot work ([reference](https://developer.android.com/reference/android/webkit/WebResourceRequest)).

## Decision
1. Host: .NET MAUI `HybridWebView`, .NET in process. Council vote 3/3.
2. Bridge: raw messages, `{id, method, path, body}` in and `{id, status, body}` out. Nothing goes in a URL, so a passphrase cannot end up in one.
3. A plain `net8.0` dispatcher (`src/Mobile/Bridge`) calls the existing use cases. The app references Application, Domain and Infrastructure, never Backend.
4. Books routes are refused until the vault is created and unlocked. Vault setup makes the books key, seals it with the vault key and deletes the raw copy.
5. Release has no INTERNET permission, `allowBackup=false`, and backup and transfer rules that exclude everything.
6. The first slice is for synthetic data only. Android books have no backup path, so a backup slice (TD-156) comes before any real-data use.

## Consequences
- The dispatcher can drift from the server's route rules. Parity tests are required, and sharing one handler set between both hosts is a later slice.
- The app project needs SDK 10 (`src/Mobile/global.json`) and stays out of `OfflineCPA.sln` and CI for now, so the APK is checked by hand. The `net8.0` `Bridge` is in the solution, and CI tests it.
- Trimming and AOT are off until reflection use (EF, adapter modules) is handled.
- **Must risk: the PII fingerprint key is stored unwrapped.** `ProtectKeyFile` is false here (its protection is Windows DPAPI), so `pii-fingerprint.key` is 32 raw bytes in app-private storage. Anyone who can read that folder (root, a forensic image) can test guesses against masked tokens. Wrapping it needs Android Keystore code, so it waits for slice 6, which must land before real data.
- **Must risk: the books key is raw for a moment.** Setup writes `truebalance.bookskey.machine` (mode 600) before the vault seals it. If setup fails or the app is killed in between, the raw file stays until the next successful setup or unlock. Slice 6 covers this too.

## Tested on 2026-12-27
x86_64 emulator, Release APK, synthetic data: vault setup, books setup, one posted entry, force-stop, wrong passphrase refused, unlock, trial balance $0.00 off, no TCP or UDP socket owned by the app, encrypted database header, no INTERNET permission, backups off. arm64-v8a compiles only; it has not run on a device.

## Rejected
BlazorWebView (adds Razor hosting a React app does not need), a native rewrite (throws away working screens), a loopback server (open port), `fetch` interception (no body).
