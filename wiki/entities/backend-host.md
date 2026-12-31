---
checked:
  OfflineCPA/src/Backend/Hosting/DesktopData.cs: 97219ff5c85bda842687f12380ca5eb4d08fe547
  OfflineCPA/src/Backend/Program.cs: 68fa72cc73cc4746d6b46a3ac2669f92216f05d4
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 88729488671dbdb141be0dade793c5aee116f79e
  OfflineCPA/src/Backend/Configuration/DotEnv.cs: 7592be1aa2f9464e5fca5199c849a4b5f852aa25
  OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs: 98f6f27b02c94a2298b2860b84e40a66d8f1b56c
  OfflineCPA/src/Application/Networking/INetworkGate.cs: 77fab7a5d681fe7d25f236857a96c4ab8fe25914
  OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs: 02bb3ad8a43a7a42152774e19d46832841585acf
  OfflineCPA/src/Backend/Backend.csproj: 9f226b909dc2abd86fc156988ec0f401c9737257
  OfflineCPA/frontend/src/shared/wire-enums.json: e17f26537f400173558e1f14f3c6498a24972583
  OfflineCPA/tests/TrueBalance.Tests/Contract/WireEnumContractTests.cs: 310c49927b97dd9c2e13c4393d473672cb50015a
  OfflineCPA/src/Application/Ledger/GetChartAccounts.cs: ad6eae8cd44296ced4090fcfa1eb31877a3cf2dc
  OfflineCPA/src/Backend/Endpoints/TemplateEndpoints.cs: 8a90abcfb56173d7c8fe3c00455aad7d9075ec49
  OfflineCPA/src/Backend/Endpoints/IEndpointModule.cs: 64ea0d433d717f99fda6bfc21be80e8cb85dd809
  OfflineCPA/src/Backend/Endpoints/EndpointModuleRegistration.cs: 09be4350fefe20e05976b9d3535c01b3978e9306
  OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs: 73c8679955c7953ec8f2b6c2473566598b420ee5
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: 0cbd6386d062bca5dca8e1a8098f22a0d0d4f254
  OfflineCPA/src/Application/Csv/CsvCell.cs: 2c4481bb8ed67a8f60c7438ad71579dfd2c73d4b
  OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs: 0795cd99ec1ac9a5da9f52218a8e29cc3a389dfe
  OfflineCPA/docker-compose.yml: bf787f349e19e2ea266c10a9dc5f17cf1f114962
  OfflineCPA/docker-compose.dev.yml: 85710bca8c67616598ad95d352f47c551a33d1e1
  OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs: d073752fbe0897640f370f91284d33450050e1c2
---
# Backend host

`Program.cs` is the composition root. `DotEnv.Load()` runs first and sets variables from `.env` only when the process does not already have them (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L50) (repo: OfflineCPA/src/Backend/Configuration/DotEnv.cs#L3-L33). A set `ConnectionStrings:DefaultConnection` means Postgres, as before; with none, `ConfigureStore` registers the encrypted SQLite store, so Server mode and the Desktop app both start with no connection string (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L262-L278).

## Wiring

Both front doors share one host builder: `BackendHost.Build(args, mode, dataFolder)` in `OfflineCPA/src/Backend/Hosting/BackendHost.cs` returns the built `WebApplication`; the console server calls it with `HostMode.Server` and the Windows app with `HostMode.Desktop`, so this page applies to both [Inferred — the builder lands with the Windows app slice; see [[windows-app]]].

The host registers adapters by convention: `AddInfrastructureAdapterModules` finds one `IAdapterModule` per Infrastructure folder, so adding an adapter needs no core edit (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L115) (repo: OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs#L8-L22). On top of the adapters, the host registers the folder watcher, its ledger use cases, including year close, one-period reopen and whole-year reopen, the statement import use cases, upload options, and no `IAiAssist` (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L110-L186). The gate and its ports are on [[network-gate]] (repo: OfflineCPA/src/Application/Networking/INetworkGate.cs#L10-L36). No CORS policy is registered: only the app's own pages may call the server (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L188). `UseSecureErrorHandling` turns on the exception handler, and one `IExceptionHandler` maps the vault-locked error to the same 400 `{"error":"Unlock the books first."}` on every route, not just the upload and privacy routes; every other exception is unchanged (repo: OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs#L11-L30). Logging clears the default providers and wraps the console one in the masking redaction provider, and `PiiOptions` binds `Pii:FingerprintKey` and anchors the key file to the app content root (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L91-L108) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L148-L171). The upload route moved to `UploadEndpoints`; see [[pii-masking]] and [[uploads]]. Swagger is built into Debug builds only and, even there, runs only in Development; a Release build has no Swagger code or package files (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L72-L74) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L212-L216) (repo: OfflineCPA/src/Backend/Backend.csproj#L10-L14).

One enum policy covers the whole API (BG-134): `AddWireEnumPolicy` adds a single `JsonStringEnumConverter(JsonNamingPolicy.CamelCase)`, and `Build` calls it, so every enum on the wire is a camelCase string; the per-enum `[JsonConverter]` attributes were removed because they overrode the policy with PascalCase, and enum reads stay case-insensitive so older PascalCase clients still bind (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L36-L41) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L78-L85). The contract is the shared fixture `frontend/src/shared/wire-enums.json`, which the frontend tests import for their mocks; `WireEnumContractTests` holds the real host serializer against it in process and asserts the same values over HTTP (repo: OfflineCPA/frontend/src/shared/wire-enums.json#L1-L17) (repo: OfflineCPA/tests/TrueBalance.Tests/Contract/WireEnumContractTests.cs#L70-L90) (repo: OfflineCPA/tests/TrueBalance.Tests/Contract/WireEnumContractTests.cs#L92-L120). `ChartAccountDto` and `TemplateRow` carry enums (`AccountType`, `PaperFormat`) instead of `ToString()` strings (repo: OfflineCPA/src/Application/Ledger/GetChartAccounts.cs#L7-L7) (repo: OfflineCPA/src/Backend/Endpoints/TemplateEndpoints.cs#L13-L13).

## Routes

A new route adds itself: write a class in `Backend/Endpoints` that implements `IEndpointModule`, register anything only it needs in `AddServices` (it may do nothing), and map it in `Map` (repo: OfflineCPA/src/Backend/Endpoints/IEndpointModule.cs#L7-L13). The class needs a public parameterless constructor (repo: OfflineCPA/src/Backend/Endpoints/IEndpointModule.cs#L3-L6). `AddEndpointModules` and `MapEndpointModules` find every non-abstract module in the Backend assembly, ordered by full name (repo: OfflineCPA/src/Backend/Endpoints/EndpointModuleRegistration.cs#L8-L35), and `Program.cs` calls each once (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L117) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L226). `BookEndpoints` holds `POST /api/books/setup` (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L23-L41); `ReportEndpoints` holds `GET /api/transactions`, `GET /api/reports/{name}` (CSV or XLSX per report, built from posted ledger entries; the names include schedule-c-map, see [[tax-maps]], and since BG-238 reconciliation), the dedicated `GET /api/reports/cash-flow` (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L133-L146), `GET /api/reports/schedule-c-map/drill-down` (the read-only transactions behind one Schedule C line or account, repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L77-L77) and `POST /api/exports/cpa-packet` (one zip per tax year, twelve reports since BG-238 added the reconciliation report, repo: OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs#L16-L30) (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L20-L82). CSV export prefixes any cell that starts with `=`, `+`, `-`, `@`, a tab or a carriage return (and is not a plain number) with a single quote, so spreadsheet apps read it as text instead of a formula (repo: OfflineCPA/src/Application/Csv/CsvCell.cs#L5-L24); the XLSX path already writes every value as text. The upload, ledger and import routes still use their own `Map*Endpoints` calls (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L224-L228). Vault routes are an endpoint module, so `Program.cs` does not map them itself (repo: OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs#L16) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L226).

## Compose

The default compose file builds the backend connection string with `Host=database` and passes the password as `PGPASSWORD`. It publishes the API on `127.0.0.1:8080` and does not publish a database port. The backend waits until Postgres is healthy (repo: OfflineCPA/docker-compose.yml#L20-L42). `docker-compose.dev.yml` publishes Postgres on `127.0.0.1:5432` for a host `dotnet run` (repo: OfflineCPA/docker-compose.dev.yml#L1-L6).

## Change it safely

A new adapter gets its own folder and module class. A new route gets its own endpoint module. Neither needs a `Program.cs` edit. Do not resolve `HttpClient` outside `INetworkGate`. Do not register a logger provider that skips [[pii-masking]]. Do not put a password literal in `Program.cs` or in compose. Keep the database off the default compose ports. See [[ledger]], [[uploads]], and [[data-and-migrations]].

## Recordkeeping basis (Release 2)

`PUT /api/books/basis` saves the accounting basis, cash or accrual, in book settings (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L25-L35). The label is stated on the report header, in each .xlsx, and in the CPA packet README; each .csv stays a plain table (repo: OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs#L72-L72).

Setting up books again as a different kind is refused with HTTP 409 before anything is written (TD-109) (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L62-L68).

## Data folder override (TD-329)

`--data-folder <full path>` or `TRUEBALANCE_DATA_FOLDER` moves the books, logs, uploads, fingerprint key, content and screens under that folder; the argument wins, and an empty value counts as not set. `DesktopData.ResolveOverride` refuses a relative path and an unwritable folder with a plain sentence, and nothing falls back to the default (repo: OfflineCPA/src/Backend/Hosting/DesktopData.cs#L48-L81). `Backend/Program.cs` reads it, copies the shipped seed charts, tax maps and screens into the folder, and keeps Server mode (repo: OfflineCPA/src/Backend/Program.cs#L10-L28). With a folder, `BackendHost.Build` writes the books and logs there too (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L275-L280).
