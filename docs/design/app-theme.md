# App theme (M5)

The modern app window for the TrueBalance frontend (`OfflineCPA/frontend`). This spec replaces
the previous ledger theme spec (deleted). Everything below is implemented in
`src/shared/theme.css`, `src/shared/icons.tsx`, `src/shell/Shell.tsx` and `src/shared/route.ts`.

## Fonts (bundled, nothing downloaded)

- `@fontsource/geist` 400/500/600/700 — UI text (`--font-ui`).
- `@fontsource/geist-mono` 400/500 — numbers and file names (`--font-mono`), tabular figures via
  `font-variant-numeric: tabular-nums` on `.mono`/`.num`.
- `@fontsource/fraunces` 500/600 — page headings only (`h1`, `h2`, `.brand-name`, `.page-title`).

The old Atkinson Hyperlegible / Young Serif packages are removed. After a build,
`grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` prints nothing: the fonts ship as files
in `node_modules` and Vite bundles them.

## Color tokens

Light is the default. Dark applies through `prefers-color-scheme: dark` **and** can be forced with
`data-theme="light"` or `data-theme="dark"` on `:root` (the media query uses `:root:not([data-theme="light"])`,
and `:root[data-theme="dark"]` always wins).

| token | light | dark |
| --- | --- | --- |
| `--bg` | `#eef1f5` | `#0a0f17` |
| `--bg2` | `#e3e8ef` | `#0f1622` |
| `--surface` | `#ffffff` | `#121a26` |
| `--surface2` | `#f6f8fb` | `#172131` |
| `--line` | `#dfe4ec` | `#223047` |
| `--lineStrong` | `#c9d1dd` | `#2e3f5a` |
| `--ink` | `#0f1b2b` | `#e7edf6` |
| `--ink2` | `#41506a` | `#b4c0d3` |
| `--muted` | `#5b687a` | `#8392a9` |
| `--accent` / `--accentInk` / `--accentSoft` | `#1858ff` / `#ffffff` / `#e6edff` | `#6f97ff` / `#06122e` / `#18264a` |
| `--ok` / `--okSoft` | `#0a7a5e` / `#e1f4ee` | `#3fcf9f` / `#0f2b23` |
| `--warn` / `--warnSoft` | `#9f5d00` / `#fdf0db` | `#f0b04a` / `#2f2410` |
| `--bad` / `--badSoft` / `--badInk` | `#c13529` / `#fbe6e3` / `#ffffff` | `#ff7d6e` / `#331816` / `#2b0b08` |
| `--masked` / `--maskedSoft` | `#b4235a` / `#fbe4ee` | `#ff7fab` / `#33162a` |
| `--f1`…`--f7` (field colors) | `#1d5cff #0b8a6a #c77d00 #c8372a #0d7794 #5b6b84 #8a5a00` | `#6f97ff #3fcf9f #f0b04a #ff7d6e #4fc6e6 #9aa9c2 #d9a54a` |

The body background is `--bg` plus two soft radial washes at ~10% strength: accent at the top
right, ok at the bottom left.

## Shape

- Panels: `border-radius: 12px` (`--r-panel`), `1px` `--line` border, `--surface` background.
- Buttons and inputs: `9px` (`--r-btn`).
- Pills (step pills, chips, badges): `999px` (`--r-pill`).
- Primary button: `--accent` background, `--accentInk` text. Quiet button: `--surface`
  background, `--lineStrong` border, `--ink` text.

## App shell

`Shell.tsx` renders, top to bottom:

1. **Title bar** (sticky): the app mark (inline SVG in `src/shared/icons.tsx`, currentColor
   strokes) + "TrueBalance" in Fraunces + the business name and tax year in muted mono (read from
   `/api/books/settings`, omitted until a read succeeds). On the right, two chips:
   a green-dot chip "Offline · books stay on this PC", and a lock chip "Books unlocked" / "Books locked"
   driven by `shared/vaultStatus.ts`.
2. **Left menu**, 212px: one item per route — icon + label, optional count badge
   (`Route.badge`). The current item is an accent-tinted pill (`aria-current="page"`). Routes with
   `section: 'setup'` sit under a "Setup" group label; `section: 'main'` routes sit above it.
   Below 860px the menu folds into a "Menu" button in the title bar that toggles it.
3. **Work canvas**:
   - Step pills for multi-step flows: every route in the current route's section, as pills, the
     current one `aria-current="step"`.
   - Page heading (`h1`, Fraunces) from the route label plus a one-line explanation per section.
   - The screen itself in a `--surface` panel, with the route's footer notes at the bottom.
   - A sticky bottom **action bar**: a quiet "Back" button on the left; on the right the keyboard
     hints (`Tab moves · Enter opens · Esc back` — Esc is wired in the shell) and a primary
     "Continue: …" button to the next step of the flow when there is one.

### First-run order

Until the books are set up (`vaultStatus.created === false`, after the first status read), the
shell opens on the setup route with the lowest `order` (Books). While the books exist but are
locked, it opens on the setup route with the highest `order` (Lock and privacy). Once unlocked,
navigation is free.

### Route type (`src/shared/route.ts`)

```ts
interface Route {
  path: string;
  label: string;
  order: number;               // gaps left on purpose: main 0/10/20/30/90, setup 100/200
  section: 'main' | 'setup';
  icon: ComponentType;         // inline SVG from src/shared/icons.tsx
  badge?: ComponentType;       // count pill in the menu item
  footer?: { networkCalls?: number; note?: string };
  component: ComponentType<{ routes: readonly Route[] }>;
}
```

Menu mapping of the existing features: Home → "Home" (main, 0); choose a folder / privacy check →
main (10, 20); sort and post → "Ledger" (main, 30, badge = waiting batches); 1099 vendors →
"1099 vendors" (main, 90, badge = vendor count); Lock and privacy → setup (200); Books → setup
(100). New main-section routes (Paper inbox, Mileage log, Expenses, Reports) fit in the order gaps
between 30 and 90; a setup-section Templates route fits between 100 and 200.

## Motion

Only under `@media (prefers-reduced-motion: no-preference)`: a 6px rise with a small stagger over
the canvas children (`@keyframes rise`), and the stage-bar fill on the privacy check
(`.intake-scan`). With reduced motion, none of it runs and the scan bar is hidden.

## Rules

- Feature CSS uses only the tokens above — no new colors or fonts.
- No network calls, CDNs, telemetry or AI SDKs in app code; fonts are bundled via Fontsource. The WebView2 runtime's own services (which app code does not control) are named in `docs/trust.md`.
