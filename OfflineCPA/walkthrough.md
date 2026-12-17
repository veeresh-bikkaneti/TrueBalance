# OfflineCPA walkthrough: what runs today

This is the Windows app in this repo. The plan lives in `../docs/specs/prompts/INDEX.md`. The live board is `../docs/backlog/backlog.md`.

## What you run

TrueBalance is one Windows program, `TrueBalance.exe`. It opens one window. The window is a WebView2 view of the app's own screens, served by a local server in the same process. That server listens on `127.0.0.1` only. A second launch does not open a second window; it brings the first one forward.

Your books stay in the data folder `%LOCALAPPDATA%\TrueBalance` (the per-user local application data folder). The books file is `truebalance.db`, encrypted SQLite. The same folder holds the document vault, the masking key, logs, and the WebView2 cache. Nothing is written next to the exe.

Outbound calls go through the network gate (`INetworkGate`). With the defaults, the gate denies them. There is no assistant registered, and the desktop process does not open its own web client except `TrueBalance.exe --self-test`.

## How to try it

On Windows, from `OfflineCPA`:

```bash
cd frontend
npm ci
npm run build
cd ..
```

Copy `frontend/dist` into `src/Desktop/wwwroot`, then:

```bash
dotnet run --project src/Desktop
```

The published check is the same one CI runs: build the screens, publish the Desktop project, then:

```bash
TrueBalance.exe --self-test
```

`--self-test` opens no window. It uses a temporary data folder, checks that the home page carries the launch token and the security headers, calls vault status with the token and without it, deletes the temporary folder, and exits 0 or 1.

## Older prototype (not the shipping path)

`docker-compose.yml` still starts Postgres, the API, and the Vite frontend for the old server layout. If a connection string is set, server mode still opens Postgres. The Windows app does not. Its books stay in the encrypted file under the data folder even when a Postgres connection string is present.
