---
checked:
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: e9b59631ad8008d4927c476303b8fb446fe80fcc
  OfflineCPA/src/Backend/Configuration/DotEnv.cs: 7592be1aa2f9464e5fca5199c849a4b5f852aa25
  OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs: 98f6f27b02c94a2298b2860b84e40a66d8f1b56c
  OfflineCPA/src/Application/Networking/INetworkGate.cs: 77fab7a5d681fe7d25f236857a96c4ab8fe25914
  OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs: 02bb3ad8a43a7a42152774e19d46832841585acf
  OfflineCPA/src/Backend/Backend.csproj: 9f226b909dc2abd86fc156988ec0f401c9737257
  OfflineCPA/src/Backend/Endpoints/IEndpointModule.cs: 64ea0d433d717f99fda6bfc21be80e8cb85dd809
  OfflineCPA/src/Backend/Endpoints/EndpointModuleRegistration.cs: 09be4350fefe20e05976b9d3535c01b3978e9306
  OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs: 005eeeec0017c469a6c5fd67c62c60485db50d15
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: 6532c8db4733b6b26d6b2460cffdaa5c3e92db7b
  OfflineCPA/src/Infrastructure/Reporting/ReportFileExporter.cs: 7add32311aa7d711b8e719e49d4530103857ea40
  OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs: 2d2c75aa591dc109bda4e7f47f370f7bc4321bca
  OfflineCPA/docker-compose.yml: bf787f349e19e2ea266c10a9dc5f17cf1f114962
  OfflineCPA/docker-compose.dev.yml: 85710bca8c67616598ad95d352f47c551a33d1e1
---
# Backend host

`Program.cs` is the composition root. `DotEnv.Load()` runs first and sets variables from `.env` only when the process does not already have them (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L40) (repo: OfflineCPA/src/Backend/Configuration/DotEnv.cs#L3-L33). A set `ConnectionStrings:DefaultConnection` means Postgres, as before; with none, `ConfigureStore` registers the encrypted SQLite store, so Server mode and the Desktop app both start with no connection string (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L236-L251).

## Wiring

Both front doors share one host builder: `BackendHost.Build(args, mode, dataFolder)` in `OfflineCPA/src/Backend/Hosting/BackendHost.cs` returns the built `WebApplication`; the console server calls it with `HostMode.Server` and the Windows app with `HostMode.Desktop`, so this page applies to both [Inferred — the builder lands with the Windows app slice; see [[windows-app]]].

The host registers adapters by convention: `AddInfrastructureAdapterModules` finds one `IAdapterModule` per Infrastructure folder, so adding an adapter needs no core edit (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L95) (repo: OfflineCPA/src/Infrastructure/AdapterModuleRegistration.cs#L8-L22). On top of the adapters, the host registers the folder watcher, its ledger use cases, including year close and reopen, the statement import use cases, upload options, and no `IAiAssist` (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L98-L141). The gate and its ports are on [[network-gate]] (repo: OfflineCPA/src/Application/Networking/INetworkGate.cs#L10-L36). No CORS policy is registered: only the app's own pages may call the server (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L156). `UseSecureErrorHandling` turns on the exception handler, and one `IExceptionHandler` maps the vault-locked error to the same 400 `{"error":"Unlock the books first."}` on every route, not just the upload and privacy routes; every other exception is unchanged (repo: OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs#L11-L30). Logging clears the default providers and wraps the console one in the masking redaction provider, and `PiiOptions` binds `Pii:FingerprintKey` and anchors the key file to the app content root (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L71-L85) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L105-L141). The upload route moved to `UploadEndpoints`; see [[pii-masking]] and [[uploads]]. Swagger is built into Debug builds only and, even there, runs only in Development; a Release build has no Swagger code or package files (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L181-L187) (repo: OfflineCPA/src/Backend/Backend.csproj#L10-L14).

## Routes

A new route adds itself: write a class in `Backend/Endpoints` that implements `IEndpointModule`, register anything only it needs in `AddServices` (it may do nothing), and map it in `Map` (repo: OfflineCPA/src/Backend/Endpoints/IEndpointModule.cs#L7-L13). The class needs a public parameterless constructor (repo: OfflineCPA/src/Backend/Endpoints/IEndpointModule.cs#L3-L6). `AddEndpointModules` and `MapEndpointModules` find every non-abstract module in the Backend assembly, ordered by full name (repo: OfflineCPA/src/Backend/Endpoints/EndpointModuleRegistration.cs#L8-L35), and `Program.cs` calls each once (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L97) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L185). `BookEndpoints` holds `POST /api/books/setup` (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L23-L41); `ReportEndpoints` holds `GET /api/transactions`, `GET /api/reports/{name}` (CSV or XLSX per report, built from posted ledger entries) and `POST /api/exports/cpa-packet` (one zip per tax year) (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L19-L66). CSV export prefixes any cell that starts with `=`, `+`, `-`, `@`, a tab or a carriage return (and is not a plain number) with a single quote, so spreadsheet apps read it as text instead of a formula (repo: OfflineCPA/src/Infrastructure/Reporting/ReportFileExporter.cs#L54-L75); the XLSX path already writes every value as text. The upload, ledger and import routes still use their own `Map*Endpoints` calls (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L183) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L188). Vault routes are an endpoint module, so `Program.cs` does not map them itself (repo: OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs#L16) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L185).

## Compose

The default compose file builds the backend connection string with `Host=database` and passes the password as `PGPASSWORD`. It publishes the API on `127.0.0.1:8080` and does not publish a database port. The backend waits until Postgres is healthy (repo: OfflineCPA/docker-compose.yml#L20-L42). `docker-compose.dev.yml` publishes Postgres on `127.0.0.1:5432` for a host `dotnet run` (repo: OfflineCPA/docker-compose.dev.yml#L1-L6).

## Change it safely

A new adapter gets its own folder and module class. A new route gets its own endpoint module. Neither needs a `Program.cs` edit. Do not resolve `HttpClient` outside `INetworkGate`. Do not register a logger provider that skips [[pii-masking]]. Do not put a password literal in `Program.cs` or in compose. Keep the database off the default compose ports. See [[ledger]], [[uploads]], and [[data-and-migrations]].
