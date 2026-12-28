---
checked:
  OfflineCPA/src/Mobile/App/App.cs: f713888e0235cf9179d028a9de0c95670e1d4783
  OfflineCPA/src/Mobile/Bridge/Dispatcher.cs: 7fc9d88875437f3ad8db23b714e9c526337c08d2
  OfflineCPA/tests/TrueBalance.Tests/Mobile/DispatcherTests.cs: 114172b4a6b51078ff19a0a6386b1cf3aa065980
  OfflineCPA/src/Mobile/App/Platforms/Android/AndroidManifest.xml: 29cc72d7f58c40b24ac1c292e7ce0e8062043595
---

# Mobile app (Android spike)

A .NET MAUI shell hosts one test page in a `HybridWebView` and hands its messages to an in-process dispatcher (repo: OfflineCPA/src/Mobile/App/App.cs#L17-L43). The React screens are not in it yet.

The dispatcher is a small route table over the same use cases the server calls (repo: OfflineCPA/src/Mobile/Bridge/Dispatcher.cs#L20-L47). Books routes wait for an unlocked vault (repo: OfflineCPA/src/Mobile/Bridge/Dispatcher.cs#L85-L147). The `/spike/` routes are throwaway proof of the money path.

One trap: `IPiiMasker.Mask` reads names from the books, so calling it while they are locked throws. A vault refusal is returned unmasked (repo: OfflineCPA/src/Mobile/Bridge/Dispatcher.cs#L48-L84).

Tests: the dispatcher runs on the desktop (repo: OfflineCPA/tests/TrueBalance.Tests/Mobile/DispatcherTests.cs#L1-L63). The manifest asks for no INTERNET permission and excludes backups (repo: OfflineCPA/src/Mobile/App/Platforms/Android/AndroidManifest.xml#L1-L6).

Decision record: `docs/adr/`, ADR 0013. Plan: `docs/plans/maui-port.md`.
