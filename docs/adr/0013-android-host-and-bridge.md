# ADR 0013: Android runs the .NET core in process, behind a message bridge

- Status: Proposed (2026-12-27). The owner accepts it by merging.

## Context
TrueBalance on Windows is a loopback server plus React in WebView2. On a phone we want the same screens and rules, with no open port and no INTERNET permission. Android has no ASP.NET Core runtime [Inferred], and `WebResourceRequest` carries no request body, so intercepting `fetch` cannot work ([reference](https://developer.android.com/reference/android/webkit/WebResourceRequest)).

## Decision
1. Host: .NET MAUI `HybridWebView`, .NET in process. Council vote 3/3.
2. Bridge: raw messages, `{id, method, path, body}` in and `{id, status, body}` out. Nothing goes in a URL, so a passphrase cannot end up in one.
3. A plain `net8.0` dispatcher (`src/Mobile/Bridge`) calls the existing use cases. The app references Application, Domain and Infrastructure, never Backend.
4. Books routes are refused until the vault is created and unlocked, so the books key is never written raw. The server does not do this.
5. Release has no INTERNET permission, `allowBackup=false`, and backup and transfer rules that exclude everything.
6. The first slice is for synthetic data only. Android books have no backup path, so a backup slice (TD-156) comes before any real-data use.

## Consequences
- The dispatcher can drift from the server's route rules. Parity tests are required, and sharing one handler set between both hosts is a later slice.
- `src/Mobile` needs SDK 10 (its own `global.json`) and stays out of `OfflineCPA.sln` and CI for now, so its checks are run by hand.
- Trimming and AOT are off until reflection use (EF, adapter modules) is handled.
- The fingerprint key is unwrapped in app-private storage until an Android Keystore slice.

## Rejected
BlazorWebView (adds Razor hosting a React app does not need), a native rewrite (throws away working screens), a loopback server (open port), `fetch` interception (no body).
