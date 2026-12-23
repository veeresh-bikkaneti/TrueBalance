---
checked:
  OfflineCPA/src/Application/Networking/INetworkGate.cs: 77fab7a5d681fe7d25f236857a96c4ab8fe25914
  OfflineCPA/src/Infrastructure/Networking/LocalNetworkGate.cs: 9b776c957e947fa9159fe6cc21371dfa74ae1058
  OfflineCPA/src/Infrastructure/Networking/DisabledIntegrationSettings.cs: bcfebc42ced358fbc1f2fd78bc986a04e2812e0e
  OfflineCPA/src/Application/Ledger/LedgerNetworkAttemptLog.cs: 97acf66ec4e0ad83f2dffc3397c4a2bf57d5d27a
  OfflineCPA/src/Domain/Ledger/LedgerEvents.cs: 1afb619ed82bfeb56570e247b7a2e26a5ab0a4eb
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 3a7b8a6ee7d270a93f7fd0259892376af60d5f42
  OfflineCPA/src/Infrastructure/Networking/ScopedNetworkAttemptLog.cs: 89c699f17af6648406dd0896dc1907cf71a05b0d
  OfflineCPA/src/Infrastructure/Networking/NetworkingModule.cs: 6b71a6d1751dd5e52d395f2e9084f4af2ad754bd
  OfflineCPA/src/Backend/Endpoints/NetworkEndpoints.cs: b772dfb75723e8370a98c3bee24412399615e83a
  OfflineCPA/src/Application/Networking/GetNetworkAttempts.cs: c090367160df62fe0795d8a48a812f2c24cafeac
  OfflineCPA/src/Application/Interfaces/ILedgerStore.cs: e2537a31b0e2eebe97c4b5dedbca2213df6fc3fd
  OfflineCPA/src/Application/Ai/IAiAssist.cs: b32faecea493216c82c0db7e88de674f29554945
  OfflineCPA/src/Infrastructure/IAdapterModule.cs: d8fef4533ad154804d873af75694525f05154305
  OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs: 98f6f27b02c94a2298b2860b84e40a66d8f1b56c
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 89668340e2ca3d05bc3fdae62ee3e79f84f15588
  OfflineCPA/src/Infrastructure/Throttle/ThrottleModule.cs: c93d3bd375057cdb2533a14ce45e9e0de35c55ac
  OfflineCPA/src/Infrastructure/Vendors/VendorsModule.cs: bcf5892b14a4a33e139b83483f9745521bfc500d
  OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkGateTests.cs: 9462be3d36fd4af7a920053bc0c86173e91c2ad1
  OfflineCPA/tests/TrueBalance.Tests/Networking/AdapterModuleTests.cs: 5d2aed7c914506f4b712d33c93dcc1e64583d9e4
  OfflineCPA/tests/TrueBalance.Tests/Networking/GateLogIsolationTests.cs: 6fc0135e933a05e783edb15705f3b48891f0e462
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs: d523fc31c2d7353786b1a097c75ae6eff864bab3
  OfflineCPA/tests/TrueBalance.Tests/Ledger/TypeNameHelper.cs: f04a70cc2a904c6be3bc1426315b5f50a10bf8d4
  OfflineCPA/tests/TrueBalance.Tests/Ledger/TypeNameHelperTests.cs: 6670dbca3b10d74c40588d8ce761a84a9e0642ad
  OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs: 7819fb045b62c6f09e201ac716d51ddd636de363
  OfflineCPA/tests/TrueBalance.Tests/Networking/NoRawHttpClientTests.cs: c2ffcfc72addeae7fc558ade39b2506d19dbf415
---
# Network gate

`INetworkGate` is the port every outbound HTTP call must pass (repo: OfflineCPA/src/Application/Networking/INetworkGate.cs#L10-L21). `LocalNetworkGate` is the only adapter. The default is deny: no client is handed out, and the attempt is still logged (repo: OfflineCPA/src/Infrastructure/Networking/LocalNetworkGate.cs#L34-L56).

## Rules

- The adapter name and host are trimmed and lowercased; the host must match a host-only pattern, so paths, queries, and user info are refused before any decision (repo: OfflineCPA/src/Infrastructure/Networking/LocalNetworkGate.cs#L18-L42).
- `DisabledIntegrationSettings` is the shipped settings source: every integration stays off until the user's own settings say otherwise (repo: OfflineCPA/src/Infrastructure/Networking/DisabledIntegrationSettings.cs#L8-L14).
- When enabled, the gate returns an `HttpClient` whose handler refuses any request for a host other than the approved one (repo: OfflineCPA/src/Infrastructure/Networking/LocalNetworkGate.cs#L52-L93).
- Each attempt writes one `LedgerAuditRecords` row with `NetworkGateDenied` or `NetworkGateGranted` and a masked summary; the two name fields keep only lowercase letters, digits, dots, dashes, and colons (repo: OfflineCPA/src/Application/Ledger/LedgerNetworkAttemptLog.cs#L25-L45) (repo: OfflineCPA/src/Domain/Ledger/LedgerEvents.cs#L3-L9) (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L3-L11).
- The wired log is the `ScopedNetworkAttemptLog` decorator: it opens a fresh scope per attempt, so the gate row is the only change that scope saves and a gate call made mid-use-case cannot commit the caller's pending work (repo: OfflineCPA/src/Infrastructure/Networking/ScopedNetworkAttemptLog.cs#L13-L27) (repo: OfflineCPA/src/Infrastructure/Networking/NetworkingModule.cs#L12-L15).
- `GET /api/network/attempts?take=` (default 200, at most 1000) lists every attempt newest first — time, the sanitized adapter name, the sanitized host only, and blocked/allowed — plus the two counts. `NetworkEndpoints` serves it and `GetNetworkAttempts` reads the audit rows through `ILedgerStore.GetAuditRecordsAsync` and parses the fixed summary, dropping anything beyond adapter and host; nothing new is stored (repo: OfflineCPA/src/Backend/Endpoints/NetworkEndpoints.cs#L17-L31) (repo: OfflineCPA/src/Application/Networking/GetNetworkAttempts.cs#L18-L70). The blocked/allowed counts come from one `ILedgerStore.CountAuditRecordsByActionAsync` count query over all gate rows, so they do not stop at the page size `take` (repo: OfflineCPA/src/Application/Networking/GetNetworkAttempts.cs#L38-L46) (repo: OfflineCPA/src/Application/Interfaces/ILedgerStore.cs#L19-L20).
- `IAiAssist` is the AI port. No implementation is registered, and any future one receives tokenized text from the PII layer, never raw values (repo: OfflineCPA/src/Application/Ai/IAiAssist.cs#L5-L18).

## Adapter registration

Each adapter folder in Infrastructure has one `IAdapterModule` class; `AddInfrastructureAdapterModules` finds them by reflection and registers their adapters, so adding one needs no core edit (repo: OfflineCPA/src/Infrastructure/IAdapterModule.cs#L3-L12) (repo: OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs#L8-L22). The host calls it once (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L115). The module list: `Infrastructure.Data`, `Infrastructure.Services`, `Infrastructure.Networking`, `Infrastructure.Reporting` (repo: OfflineCPA/src/Infrastructure/Networking/NetworkingModule.cs#L8-L15). Throttle and Vendors register the same way, one module class in each folder (repo: OfflineCPA/src/Infrastructure/Throttle/ThrottleModule.cs#L1-L12) (repo: OfflineCPA/src/Infrastructure/Vendors/VendorsModule.cs#L1-L12).

## Tests

`NetworkGateTests` covers default deny, granted path, per-adapter enablement, and sanitized summaries (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkGateTests.cs#L11-L77). `AdapterModuleTests` asserts the scan registers each port and registers no `IAiAssist` (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/AdapterModuleTests.cs#L10-L61). `GateLogIsolationTests` proves the gate row commits in its own scope while the caller's pending row stays pending (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/GateLogIsolationTests.cs#L17-L38).

`LedgerArchitectureTests.Only_networking_modules_reference_http_or_sockets` fails if any type outside `Application.Networking` and `Infrastructure.Networking` touches the blocked families: `System.Net.Http`, `System.Net.Sockets`, `System.Net.WebSockets`, `System.Net.Mail`, `System.Net.WebClient`, `System.Net.WebRequest`, `System.Net.HttpWebRequest`, and `System.Net.Dns` (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs#L51-L88). NetArchTest matches a dependency name as a dotted segment chain of the referenced type's full name, so each name covers its whole namespace or type (source: https://github.com/BenMorris/NetArchTest, src/NetArchTest.Rules/Dependencies/DataStructures/NamespaceTree.cs, GetAllMatchingNames). [Confidence: High] Nested failing names map to their outer type through `TypeNameHelper`, so a nested type can no longer slip past the rule (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/TypeNameHelper.cs#L9-L15) (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/TypeNameHelperTests.cs#L5-L31). A probe test exercises both mechanics against a deliberate `System.Net.Dns` probe in the test assembly (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs#L90-L103). `NetworkSentinelTests` runs the main flows while sampling `/proc/net/tcp` and `/proc/net/tcp6` (on Linux) or `netstat -ano -p tcp` rows that carry this process id (on Windows; on any other system it returns early) and fails naming any non-loopback endpoint that appears on a socket this process owns; socket inodes come from `/proc/self/fd`, read fresh on every sampling pass (a set read once would miss a socket the flows open), and the sentinel fails outright on Linux if the fd directory cannot be read; other processes' connections cannot fail it. The raw link target is read with `FileInfo.LinkTarget` (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs#L21-L130) (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs#L219-L250). Two reader tests cover it: a synthetic fd directory asserts the raw `socket:[N]` target, and a live loopback listener asserts its inode lands in the set (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs#L171-L217). A third reader test feeds sample `netstat` text and asserts only this process's open, non-loopback rows are kept (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs#L117-L132). `NoRawHttpClientTests` scans every `.cs` file under `OfflineCPA/src` and fails if `new HttpClient`, `HttpClientFactory` or `AddHttpClient` appears anywhere except `LocalNetworkGate.cs` and the desktop `SelfTestRunner.cs`, and checks that the PDF library references no `System.Net` assembly (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NoRawHttpClientTests.cs#L1-L75). [Tested]

## Change it safely

A new integration goes in its own adapter folder with its module class; it calls `TryOpenClientAsync` with its name and host and never builds its own `HttpClient`. Gate rows are append-only like the rest of [[event-log]]. See [[backend-host]] and [[uploads]].

## The sentinel reads loopback correctly (BG-204)

`/proc/net/tcp` writes IPv4 addresses in host byte order, so 127.0.0.1 appears as `0100007F` and the IPv4-mapped form as `0000000000000000FFFF00000100007F`. `IsLoopback` now decodes the last byte of the written hex (and the `::ffff:` mapped form) instead of reading it as a prefix, which had made every in-process loopback socket — the test host of the fresh-launch tests — look like an outbound connection and turned the backend check red on main (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs#L291-L310). The check still only allows loopback; what the app may open is unchanged (repo: OfflineCPA/tests/TrueBalance.Tests/Networking/NetworkSentinelTests.cs#L193-L215).
