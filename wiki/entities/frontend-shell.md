---
checked:
  OfflineCPA/frontend/src/main.tsx: 3d7150da80e43e3650342aa4758fa8b74e95d6d6
  OfflineCPA/frontend/src/App.tsx: defe7c6c8a890b72dcbeedc7d04a60506f1a11e6
  AGENTS.md: d4872b7b8ff1b9704748aee4d5756e10b01624ae
  OfflineCPA/frontend/src/shared/route.ts: 21941430db3d97d017d87b933d43c7e747d5d149
  OfflineCPA/frontend/src/features/home/route.tsx: cb99d97eb74140f42391fea28fb5c6d69c274529
  OfflineCPA/frontend/src/shell/Shell.tsx: 192a9e20289e2c7465bdcb3e04cb00b6c08f63d8
  OfflineCPA/frontend/src/shared/vaultStatus.ts: 4966e48a963b891cc4a0ebfab37f6c8824e3217d
  OfflineCPA/frontend/src/features/vault/route.tsx: ad9a533bd138a86250906d3c294126c6e53e8330
  OfflineCPA/frontend/src/features/vendors/route.tsx: 6316a3168efc700e77fa926dc78af9d8922a725b
  OfflineCPA/frontend/src/features/setup/route.tsx: 2055cf044fcdefddf719afaaa03a751e64519401
  OfflineCPA/frontend/src/shell/steps.ts: 33d8fbcacf84467a905ba9fd4e075f6a3757923a
  OfflineCPA/frontend/src/shell/useMotion.ts: de1e60f27bca6cca4c65f1c539edecf5273b172d
  OfflineCPA/frontend/src/shell/useHashPath.ts: 10cd8757d2da966c2282cc5f5398ee38a244e586
  OfflineCPA/frontend/src/shared/api.ts: 8bb52b159e176a72f44ad7586adae9fe0b0c3b19
  OfflineCPA/frontend/vite.config.ts: 951e75222113e0d31523c078e517ead190074877
  OfflineCPA/frontend/.eslintrc.cjs: ce2ca463a55b5470104563a55db8ef1b3e1fa13e
  OfflineCPA/frontend/package.json: 75c25c2df0286defcd1bd081d29ff77972ff9749
  docs/adr/0003-clean-architecture-ports-adapters.md: c9c7256eea1b992b1d2443ea30a1356ec0de5388
---
# Frontend shell

The app is a small shell with a place for every screen. `main.tsx` mounts `App` (repo: OfflineCPA/frontend/src/main.tsx#L1-L10). `App` collects the screens and hands them to `Shell` (repo: OfflineCPA/frontend/src/App.tsx#L1-L10). The shell draws the six-step path, a header and one sheet. Home has no step, so it stays off the path. Step 1, set up books, is the setup screen. Steps 3 and 4 share one feature folder, so that folder exports `routes` and `App` reads the list.

## Add a screen

Make a folder. Shared files and the shell stay as they are. A folder with one screen exports `route`. A folder with two steps exports `routes`.

1. Draw the mockup in `docs/mockups/` first (repo: AGENTS.md#L72).
2. Add `src/features/<name>/` with your component.
3. Add `src/features/<name>/route.tsx` that exports `route`: `path`, `label`, `order` and `component`, and optionally `step` (1 to 6, puts the screen on the path) and `footer` (repo: OfflineCPA/frontend/src/shared/route.ts#L1-L25). Copy Home (repo: OfflineCPA/frontend/src/features/home/route.tsx#L1-L4). The setup screen is the example with a step (repo: OfflineCPA/frontend/src/features/setup/route.tsx#L1-L10).

`App` finds the file with `import.meta.glob('./features/*/route.tsx', { eager: true })` and keeps a feature that exports `route` or `routes` (repo: OfflineCPA/frontend/src/App.tsx#L7-L9). Vite replaces that call at build time, and the pattern has to be a literal string ([Vite 6 glob import docs](https://github.com/vitejs/vite/blob/v6.4.5/docs/guide/features.md#glob-import-caveats)) [High 1/1]. Pick an unused `path`, and leave gaps in `order` so the next screen fits. Home is `/` at order 0.

## Shell

`Shell` sorts the routes by `order`, fills the six fixed path slots from the screens' `step` (a missing feature shows "Not available yet"), draws the current screen or the not-found page in the sheet, and passes the sorted routes to the screen (repo: OfflineCPA/frontend/src/shell/Shell.tsx#L1-L86). The Books seal follows vault status. It shows "Books: locked", in the amber lock color, until a status read says the books are open. A failed read leaves it locked (repo: OfflineCPA/frontend/src/shell/Shell.tsx#L33-L36) (repo: OfflineCPA/frontend/src/shared/vaultStatus.ts#L1-L68). Step 2 is `#/vault` and step 6 is `#/vendors` (repo: OfflineCPA/frontend/src/features/vault/route.tsx#L1-L11) (repo: OfflineCPA/frontend/src/features/vendors/route.tsx#L1-L11). The six slots and their small lines are in `steps.ts` (repo: OfflineCPA/frontend/src/shell/steps.ts#L1-L15). The look is in `shared/theme.css`; see [[local-server-lock]] for the token that the page carries. Motion runs only when reduced motion is not requested (repo: OfflineCPA/frontend/src/shell/useMotion.ts#L1-L13). Addresses look like `#/accounts`, read by `useHashPath`, so there is no router library and no server fallback to set up (repo: OfflineCPA/frontend/src/shell/useHashPath.ts#L1-L9).

## Talking to the backend

Use `api()` from `shared/api.ts`. It is the one place that calls `fetch` for JSON, adds `VITE_API_URL` (default `/api`), sends the launch token from the page as `X-TrueBalance-Token`, sends and reads JSON, and throws `ApiError` with the server's `error` text and the status (repo: OfflineCPA/frontend/src/shared/api.ts#L1-L57). It still has no file upload, so the intake feature posts the file itself with that same base and token. The Vite dev server proxies `/api` to `http://localhost:8080` (repo: OfflineCPA/frontend/vite.config.ts#L8-L15).

## Import boundaries

ESLint's `no-restricted-imports` keeps features apart: inside a feature, import your own files with `./` and shared code with `../../shared/...`. Keep shared imports in files at the top of your feature folder, because a deeper `../../../shared` path is rejected too. `shared/` may not import `shell/` or `features/` (repo: OfflineCPA/frontend/.eslintrc.cjs#L30-L55). The rule reads `import` and `export ... from` lines, so don't sneak around it with `import()`. ESLint stays on version 8, and one extra override keeps our rule set steady on top of the `typescript-eslint` 8 preset (repo: OfflineCPA/frontend/.eslintrc.cjs#L18-L29).

## Tests

`npm test` runs Vitest with React Testing Library in jsdom (repo: OfflineCPA/frontend/package.json#L6-L11) (repo: OfflineCPA/frontend/vite.config.ts#L16-L19). CI runs it after lint.

## Planned, not built

ADR 0003 (accepted) names the target screens: setup wizard, transactions, reconcile, reports, and settings / network log (repo: docs/adr/0003-clean-architecture-ports-adapters.md#L15). The old one-screen dashboard is gone; its backend routes are untouched.

## Change it safely

Do not add a CDN, a web font, or telemetry. See [[backend-host]] and [[uploads]].
