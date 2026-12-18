---
checked:
  AGENTS.md: 563d6ae8364a4c13f5b2eedc3540e00847dd4c25
  OfflineCPA/frontend/.eslintrc.cjs: ce2ca463a55b5470104563a55db8ef1b3e1fa13e
  OfflineCPA/frontend/package.json: fbf0aac92fc860b168c9c4cc0c99df0f7e904b01
  OfflineCPA/frontend/src/App.tsx: defe7c6c8a890b72dcbeedc7d04a60506f1a11e6
  OfflineCPA/frontend/src/a11y-screens.test.tsx: 5ad27a833b14acadce794a22d288d012919bc228
  OfflineCPA/frontend/src/features/home/Home.tsx: cbcb39aaf351a88743f9a877d5cc993a43b0d8c8
  OfflineCPA/frontend/src/features/home/route.tsx: bd79458969ae0b003509f0c06055a0f01bbe00ad
  OfflineCPA/frontend/src/features/ledger/LedgerScreen.tsx: 78d81fcf43c9bfbf3b9a397d28c9d6b744dec43a
  OfflineCPA/frontend/src/features/ledger/route.tsx: b02d08dcd6385f335f8de74d6830374af05f5038
  OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx: 553a527da14b731b547fff88b898cb414a469f1b
  OfflineCPA/frontend/src/features/reports/route.tsx: eaa7f9c679d1e0dea6c1b4fdad41cb33d679d2bf
  OfflineCPA/frontend/src/features/setup/SetupScreen.tsx: 2275e1749a1b31cf8db68e21f687a8134a9901a6
  OfflineCPA/frontend/src/features/setup/route.tsx: 983b396b7c5cd9b6ef83ea77cd17623a23b2cc4b
  OfflineCPA/frontend/src/features/vault/route.tsx: f605972044707e2e13156a801043b2bd2a9c6394
  OfflineCPA/frontend/src/main.tsx: 22500dd20253d76885167fa8fed46b45e2db7770
  OfflineCPA/frontend/src/setup-walkthrough.test.tsx: a8bc456fab2cb4c239b2aff7d8d88918fa0ec3ba
  OfflineCPA/frontend/src/shared/StepEyebrow.tsx: 33bbf074def5468bc8892eb9a9b9291eb405e921
  OfflineCPA/frontend/src/shared/api.ts: eee7f548a1d46fee90d6b0613dc12d78cb8f863c
  OfflineCPA/frontend/src/shared/assets.ts: a94a45eac44167b3219c71a1fad38229085c51ea
  OfflineCPA/frontend/src/shared/contrast.test.ts: 643b09b336b5d80a65fcce9802abb7478a4b0a16
  OfflineCPA/frontend/src/shared/route.ts: ba48b9129749341940f4626605722e3f5012d1a8
  OfflineCPA/frontend/src/shared/steps.ts: 625ec246e816334b4dd2ec1d50d0621f41ef8f1a
  OfflineCPA/frontend/src/shared/theme.css: 05a44db4d2ee1f3a87f7cec1ff0f063daa58e124
  OfflineCPA/frontend/src/shell/ErrorBoundary.tsx: abe7776773a438be43c33f09a264e0d372fed7ec
  OfflineCPA/frontend/src/shell/Shell.tsx: 3511e054bd8653fbdff6737f549c4bf0a5dd494b
  OfflineCPA/frontend/src/shell/useHashPath.ts: 10cd8757d2da966c2282cc5f5398ee38a244e586
  OfflineCPA/frontend/vite.config.ts: 52eac5977b1a4fea6c882acf796094afa12a0111
  OfflineCPA/src/Application/Reports/BuildReport.cs: aab0c939e788d61222a0b7d2bd10ba79b44850f2
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: 64601a9b74058f0cd8fbc77d463b429ceae39daf
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: 693d43ca41e8efd659c5651bf0f54e64d706fffb
  OfflineCPA/src/Backend/Security/SecurityHeadersMiddleware.cs: ecb0ca04ab03af661475d5a3deda00575c6fef45
  docs/adr/0003-clean-architecture-ports-adapters.md: c9c7256eea1b992b1d2443ea30a1356ec0de5388
---
# Frontend shell

The app is a small shell with a place for every screen. `main.tsx` mounts `App` inside an error boundary, so one screen's render error shows a plain-words panel with a way back instead of an empty root (repo: OfflineCPA/frontend/src/main.tsx#L1-L13) (repo: OfflineCPA/frontend/src/shell/ErrorBoundary.tsx#L1-L40). Home shows the backup reminders, a first-run list until opening balances and a statement are in, counts of what is waiting (statement lines, including a line whose other side is booked but not matched yet; expenses, including a ready one with no "came out of" account; papers), and links to six screens (repo: OfflineCPA/frontend/src/features/home/Home.tsx#L1-L60). `App` collects the screens and hands them to `Shell` (repo: OfflineCPA/frontend/src/App.tsx#L1-L10). The shell draws the six-step path, a header and one sheet. Home has no step, so it stays off the path. Step 1, set up books, is the setup screen. Steps 3 and 4 share one feature folder, so that folder exports `routes` and `App` reads the list.

## Add a screen

Make a folder. Shared files and the shell stay as they are. A folder with one screen exports `route`. A folder with two steps exports `routes`.

1. Draw the mockup in `docs/mockups/` first (repo: AGENTS.md#L70).
2. Add `src/features/<name>/` with your component.
3. Add `src/features/<name>/route.tsx` that exports `route`: `path`, `label`, `order` and `component`, and `section` ('main' or 'setup', which menu group it sits in), `icon` and an optional `badge` and `footer` (repo: OfflineCPA/frontend/src/shared/route.ts#L1-L25). Copy Home (repo: OfflineCPA/frontend/src/features/home/route.tsx#L1-L4). The setup screen is the example with a step (repo: OfflineCPA/frontend/src/features/setup/route.tsx#L1-L10).

`App` finds the file with `import.meta.glob('./features/*/route.tsx', { eager: true })` and keeps a feature that exports `route` or `routes` (repo: OfflineCPA/frontend/src/App.tsx#L7-L9). Vite replaces that call at build time, and the pattern has to be a literal string ([Vite 6 glob import docs](https://github.com/vitejs/vite/blob/v6.4.5/docs/guide/features.md#glob-import-caveats)) [High 1/1]. Pick an unused `path`, and leave gaps in `order` so the next screen fits. Home is `/` at order 0.

## Shell

`Shell` draws the modern app window: a title bar with the app mark, the business name and year, an offline chip and the Books lock chip, then a 212px left menu built from the routes (`section` main or setup, `icon`, optional `badge`) and the work canvas with step pills, a Fraunces page heading and a sticky action bar (repo: OfflineCPA/frontend/src/shell/Shell.tsx#L36-L188). First-run order holds: the lowest-order setup route (Books) until the books are created, and the lock route while they are locked. The lock route also stays reachable while no vault exists yet, because setup is one path that ends on the passphrase and recovery-code step, and that step now sits right after Books in the flow (repo: OfflineCPA/frontend/src/shell/Shell.tsx#L76-L88) (repo: OfflineCPA/frontend/src/features/vault/route.tsx#L6-L14). The Books step asks for an optional business name, as the approved setup mockup draws it, and the summary reads it back (repo: OfflineCPA/frontend/src/features/setup/SetupScreen.tsx#L140-L170). The look is in `shared/theme.css` per `docs/design/app-theme.md`; motion runs only when reduced motion is not requested. The Paper inbox screen and the pipeline behind it are in [[paper-inbox]]. Addresses look like `#/accounts`, read by `useHashPath`, so there is no router library and no server fallback to set up (repo: OfflineCPA/frontend/src/shell/useHashPath.ts#L1-L9).

## Talking to the backend

Use `api()` from `shared/api.ts`. It is the one place that calls `fetch` for JSON, adds `VITE_API_URL` (default `/api`), sends the launch token from the page as `X-TrueBalance-Token`, sends and reads JSON, and throws `ApiError` with the server's `error` text and the status (repo: OfflineCPA/frontend/src/shared/api.ts#L1-L57). It still has no file upload, so the intake feature posts the file itself with that same base and token. The Vite dev server proxies `/api` to `http://localhost:8080` (repo: OfflineCPA/frontend/vite.config.ts#L8-L15).

## Import boundaries

ESLint's `no-restricted-imports` keeps features apart: inside a feature, import your own files with `./` and shared code with `../../shared/...`. Keep shared imports in files at the top of your feature folder, because a deeper `../../../shared` path is rejected too. `shared/` may not import `shell/` or `features/` (repo: OfflineCPA/frontend/.eslintrc.cjs#L30-L55). The rule reads `import` and `export ... from` lines, so don't sneak around it with `import()`. ESLint stays on version 8, and one extra override keeps our rule set steady on top of the `typescript-eslint` 8 preset (repo: OfflineCPA/frontend/.eslintrc.cjs#L18-L29).

## Tests

The build never inlines a font: `assetsInlineLimit` refuses every font file, because the strict CSP allows `font-src 'self'` and a base64 data URL is blocked, which drew blank dashes on the paper inbox (repo: OfflineCPA/frontend/src/shared/assets.ts#L1-L19) (repo: OfflineCPA/frontend/vite.config.ts#L15-L20) (repo: OfflineCPA/src/Backend/Security/SecurityHeadersMiddleware.cs#L9-L12). `npm test` runs Vitest with React Testing Library in jsdom (repo: OfflineCPA/frontend/package.json#L6-L11) (repo: OfflineCPA/frontend/vite.config.ts#L24-L27). CI runs it after lint. A fresh install is walked end to end from the Books step to the unlock screen with no API shortcut (repo: OfflineCPA/frontend/src/setup-walkthrough.test.tsx#L1-L120).

## Reports

Reports is one main-menu screen at `/reports`, order 70. The footer note is "Not tax advice." (repo: OfflineCPA/frontend/src/features/reports/route.tsx#L5-L12). Four tabs use the mockup names: Reports, Close the year, Accounting basis, and Audit log. The 1099 summary stays on Vendors. `GET /api/reports/{name}?format=json` returns the report columns, rows, period label, and warnings. csv and xlsx stay file downloads (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L51-L70). Close the year reads periods already in the store. The audit log reads those rows and masks the detail text (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L90-L105). Accounting basis is a label on the screen. It is not saved yet.

## Ledger

The Ledger screen is a main-menu route at `/ledger`, order 35, with its own chart icon and a status chip "Offline · books stay on this PC" (repo: OfflineCPA/frontend/src/shell/Shell.tsx#L116-L119). One screen holds the tabs Accounts, Register, Journal entry, Opening balances, and Add account. It reads the chart, balances, and a register, searches entries, and posts, reverses, and saves opening balances on the ledger routes that already exist (repo: OfflineCPA/frontend/src/features/ledger/LedgerScreen.tsx#L74-L238). Add account stays disabled. Nothing in the API creates an account, so the form stays off and the built-in warning stays on it (repo: OfflineCPA/frontend/src/features/ledger/LedgerScreen.tsx#L916-L959).

## Planned, not built

ADR 0003 (accepted) names the target screens: setup wizard, transactions, reconcile, reports, and settings / network log (repo: docs/adr/0003-clean-architecture-ports-adapters.md#L15). Reports now has a screen (repo: OfflineCPA/frontend/src/features/reports/route.tsx#L5-L12). Reconcile does not. The old one-screen dashboard is gone; its backend routes are untouched.

## Change it safely

Do not add a CDN, a web font, or telemetry. See [[backend-host]] and [[uploads]].

## The close-year tab (Release 2)

The close-year tab locks the calendar year on screen and picks its reopen target from the locked periods inside that year only, so a locked month of another year can never be reopened from here by accident (repo: OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx#L150-L158) (repo: OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx#L495-L505). The tax-line summary names its totals "tax lines only" and lists "Income not on a tax line" and "Expenses not on a tax line" apart, so those totals never pass for the profit and loss (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L282-L290).

## Escape, steps and the two checks

Escape backs out of a screen only when the focus is not in a text field, a select or a contenteditable area (repo: OfflineCPA/frontend/src/shell/Shell.tsx#L91-L103). The shell pills and the "Step N of M" line read one list of routes, so the two cannot disagree (repo: OfflineCPA/frontend/src/shared/steps.ts, repo: OfflineCPA/frontend/src/shared/StepEyebrow.tsx). Two checks ride in the normal frontend run: an axe pass over the main screens (repo: OfflineCPA/frontend/src/a11y-screens.test.tsx#L1-L203) and a contrast test that computes WCAG ratios from the theme in light and dark (repo: OfflineCPA/frontend/src/shared/contrast.test.ts#L1-L138).