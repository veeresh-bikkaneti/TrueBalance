---
checked:
  docs/adr/0011-local-modular-monolith.md: 4792ef60fdc033c952b3dc6d252ba9138881bb26
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: d80ca6bd0110c536374697246c6b80b7d611d08c
  OfflineCPA/src/Application/Networking/INetworkGate.cs: 77fab7a5d681fe7d25f236857a96c4ab8fe25914
  OfflineCPA/src/Infrastructure/Networking/LocalNetworkGate.cs: 9b776c957e947fa9159fe6cc21371dfa74ae1058
  OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs: 98f6f27b02c94a2298b2860b84e40a66d8f1b56c
  OfflineCPA/src/Application/Interfaces/IStatementImporter.cs: 815216298b5b0524f1ab804254586bce3abc1586
  OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs: 721333e68616e770537975a1c1b5eee4948819ac
  OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs: 1c99831fec9ea6253eb5317adc331239a2e4c665
  OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs: c415dfe5da0a6f06d4afd1ac843063e72b8964bf
  OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs: c61efb620e2001b465fc51ef21fa4160cd12dd22
  OfflineCPA/src/Infrastructure/Migrations/20261124120000_InitialCreate.cs: eb9d9a85324ec58feec91a70cb926d375c48342b
  OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs: e9a88657b2bea914a76921239982eba4df689c19
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 89668340e2ca3d05bc3fdae62ee3e79f84f15588
  OfflineCPA/docker-compose.yml: bf787f349e19e2ea266c10a9dc5f17cf1f114962
  docs/adr/0003-clean-architecture-ports-adapters.md: c9c7256eea1b992b1d2443ea30a1356ec0de5388
  OfflineCPA/frontend/src/App.tsx: defe7c6c8a890b72dcbeedc7d04a60506f1a11e6
  OfflineCPA/frontend/package.json: fbf0aac92fc860b168c9c4cc0c99df0f7e904b01
---
# Knowledge Base Overview

Code map for agents. Read [[index]] first, then one module page, then only the files that page cites.

## What is built

The app is one local process. ADR 0011 (accepted) names the modules Ledger, Import, PII/Masking, Vault, TaxMaps, Reporting, and Settings, and keeps domain events in memory (repo: docs/adr/0011-local-modular-monolith.md#L13-L16).

[[ledger]] is the double-entry book: draft, post, reverse, lock, close a calendar year, reopen one period or a whole year, balances, one account register, and entry search (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L132). Rules are on [[double-entry-invariants]]. The audit table is [[event-log]].

[[network-gate]] is the plug-in boundary: the ports in Application, the default-deny `INetworkGate` adapter, and `IAiAssist` with no implementation. Adapters register by module scan (repo: OfflineCPA/src/Application/Networking/INetworkGate.cs#L10-L36) (repo: OfflineCPA/src/Infrastructure/Networking/LocalNetworkGate.cs#L16-L56) (repo: OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs#L8-L22). The types renamed with it: `ILocalFileParser` is now `IStatementImporter` (repo: OfflineCPA/src/Application/Interfaces/IStatementImporter.cs#L10-L16).

[[statement-import]] stages statement rows for review before posting. [[uploads]] seals a file under a generated name (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L203). [[pii-boundary]] records what that does and does not mask. [[charts-of-accounts]] seeds three JSON kinds through `POST /api/books/setup` (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L13) (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L13-L31). [[data-and-migrations]] is the EF model and the `InitialCreate` and `LedgerCore` migrations (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L6) (repo: OfflineCPA/src/Infrastructure/Migrations/20261124120000_InitialCreate.cs#L9) (repo: OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs#L17). [[backend-host]] loads `.env`, picks Postgres when a connection string is set and the encrypted SQLite store otherwise, and the compose file points the backend at `Host=database` (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L50) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L263-L279) (repo: OfflineCPA/docker-compose.yml#L27).

[[frontend-shell]] collects each feature folder. Steps 3 and 4 share the intake folder, and step 5 is imports. Reconcile, reports and settings are planned in ADR 0003, not built (repo: docs/adr/0003-clean-architecture-ports-adapters.md#L15) (repo: OfflineCPA/frontend/src/App.tsx#L4-L10).

## How to use this map

Read [[index]], then the module page, then only the files that page cites. The `checked:` hashes are `git hash-object` of those files.

## Test dependencies

`axe-core` is a frontend dev dependency and runs inside the existing vitest run, with no network call at test time (repo: OfflineCPA/frontend/package.json#L1-L40).