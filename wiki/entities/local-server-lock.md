---
checked:
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 187d66b9e9f562ddbdafb02393271212419fe96a
  OfflineCPA/src/Backend/Program.cs: 4d72d8c1e5798e7106b93ac9c6181a391c03953e
  OfflineCPA/src/Backend/Security/LaunchToken.cs: 4b321fb3e9fca2c1104820546941ed8d470b128e
  OfflineCPA/src/Backend/Security/LaunchPage.cs: 6fa27a0f8a10eedb62c148690f1a5d44442a6732
  OfflineCPA/src/Backend/Security/LocalServerOptions.cs: 826824991c713449ab76ff4f09f517937a8ebbfa
  OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs: 69a9a580a08baf7aec2591a4022c2edc420f1c46
  OfflineCPA/src/Backend/Security/SecurityHeadersMiddleware.cs: ecb0ca04ab03af661475d5a3deda00575c6fef45
  OfflineCPA/tests/TrueBalance.Tests/Security/LocalRequestGuardTests.cs: c4e9a475ca6eb6005f02a15103ef1d54e1afb252
  OfflineCPA/frontend/src/shared/api.ts: eee7f548a1d46fee90d6b0613dc12d78cb8f863c
---
# Local server lock

The server runs on the user's PC and must answer only TrueBalance's own screens. Three things stop other web pages: a fixed loopback address, a Host check, and an Origin check on writes. A launch token gates `/api`. [Inferred] These are design choices in this repo, not a claim about any browser's behaviour.

## What the code does

- **Loopback only.** Kestrel listens on `IPAddress.Loopback` with the configured port (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L69-L69). Port zero lets the system pick one. The real port is read back once the server has started, and the guard uses it from then on (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L199-L203).
- **Order of checks.** `SecurityHeadersMiddleware` runs first, so every answer carries the headers, including refusals (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L218-L219). Then `LocalRequestGuardMiddleware` runs the checks in this order:
  1. The `Host` header must be `127.0.0.1:<port>`, otherwise 421 and no endpoint runs (repo: OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs#L1-L123).
  2. A POST, PUT, PATCH or DELETE with an `Origin` header other than the server's own gets 403.
  3. An `/api` request without the `X-TrueBalance-Token` header that matches gets 401, with one plain message. The token is never logged.
- **No CORS.** No CORS policy is registered, so a browser refuses cross-origin reads by default (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L187).
- **Launch token.** `LaunchToken.Generate` makes 32 random bytes as URL-safe base64, 43 characters, in memory only. The comparison is constant-time (repo: OfflineCPA/src/Backend/Security/LaunchToken.cs#L1-L40). `LaunchPage.InjectToken` writes it into a page's `<head>` as `<meta name="tb-token">` (repo: OfflineCPA/src/Backend/Security/LaunchPage.cs#L1-L20). Nothing serves that page on `main`; the Windows app slice serves it at `/` in both host modes, and the desktop window is another front door behind the same lock: it loads `http://127.0.0.1:<port>/` and the shell sends the token on every call (repo: OfflineCPA/frontend/src/shared/api.ts#L1-L57). See [[windows-app]]. [Inferred]
- **Headers.** Every response gets `Content-Security-Policy`, `X-Content-Type-Options: nosniff` and `Referrer-Policy: no-referrer`. Responses under `/api` also get `Cache-Control: no-store` (repo: OfflineCPA/src/Backend/Security/SecurityHeadersMiddleware.cs#L1-L34).
- **Logs.** The framework's request-diagnostics log is kept at warning level only, because its normal line writes the query string (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L108). The guard writes nothing to the log.
- **Development.** `LocalServer:DevServerOrigin` is honoured only in the Development environment. Its host is accepted in place of the loopback host, and a request from it may skip the token. Outside Development the value is ignored (repo: OfflineCPA/src/Backend/Security/LocalServerOptions.cs#L1-L16) (repo: OfflineCPA/src/Backend/Security/LocalRequestGuardMiddleware.cs#L94-L121).
- **Client.** `shared/api.ts` reads the meta tag once and sends the token on every call (repo: OfflineCPA/frontend/src/shared/api.ts#L1-L57).

## Tests

`LocalRequestGuardTests` runs the middleware on an in-memory test server. It covers the 421, 401 and 403 answers, the absence of CORS headers, the headers on every response, `no-store` on `/api`, the development-only origin, token shape and matching, and the meta tag (repo: OfflineCPA/tests/TrueBalance.Tests/Security/LocalRequestGuardTests.cs#L1-L174).

## Change it safely

Keep the order of the checks. A new `/api` route is covered without edits, because the guard matches the path prefix. Do not add a CORS policy, and do not bind to any address other than loopback. Compose does not work with the loopback lock yet; the Docker slice will fix it. This slice does not change the Docker compose files. Whether the loopback listener works inside the container is not checked here, so it must be settled before Docker reuses this server (see [[backend-host]]). See also [[frontend-shell]] and [[network-gate]].
