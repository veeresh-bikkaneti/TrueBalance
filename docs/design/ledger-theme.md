# Ledger theme

This is the look of the app, written in plain words so later slices can read it from the repo. The values are in `OfflineCPA/frontend/src/shared/theme.css`. The design was approved as a mockup with example data only. [Inferred] The mockup file is not in this repo.

## Look

An accountant's green columnar pad. A numbered six-step path runs across the top. One ruled sheet sits below it, with a red double margin rule on its left. Red marks redaction and totals. Amber marks what the privacy check found.

## Colors

All colors are tokens on `:root` (paper, sheet, rule, ink, muted, green, red, amber, and their soft variants). Dark values apply when the reader's system is dark, or when the page sets `data-theme="dark"`. A page sets `data-theme="light"` to force the light values. No screen or feature hard-codes a color.

## Fonts

Three fonts ship inside the app, from the `@fontsource` packages at 5.3.0, under the SIL Open Font License 1.1 (npm `license` field: OFL-1.1) [Moderate 1/1]. They are imported in `theme.css`, so Vite bundles the `woff2` and `woff` files into `dist`.

- Young Serif for headings.
- Atkinson Hyperlegible Next for body text.
- Atkinson Hyperlegible Mono for labels and figures.

If a font is missing, the system fallback in the token list is used.

## The six-step path

| Step | Label | Small line |
| --- | --- | --- |
| 1 | Set up books | Who they're for |
| 2 | Lock them | Your passphrase |
| 3 | Choose a folder | Where your papers are |
| 4 | Privacy check | Find and mask |
| 5 | Sort and post | Pick categories |
| 6 | 1099 vendors | From your W-9s |

A screen joins the path by exporting `step` (a number from 1 to 6) in its `route.tsx`. The current step is marked with `aria-current="step"`. Steps before it show a tick. A step with no screen shows as "Not available yet" and cannot be followed. Each step is a link, so it works from the keyboard.

## The sheet and the seals

The header carries the title, one line of plain words, and three seals: "Windows app, this PC", "Internet: not used", and "Books: open". The seal for locked books uses the amber style. Each sheet ends with a small footer: "Stored: this PC, encrypted", then "Network calls: N" when the screen passes a count, then an optional note.

## Motion

Motion is decoration only. The load-in animation runs only when the reader has not asked for reduced motion. The shell adds the `load-in` class only in that case, so no animation class is present when reduced motion is set. [Inferred] This is a deviation from the spec's media-query-only gate: the class lets a test check the rule, and the CSS keeps the same timing.

## Where it lives

- Tokens, fonts and base styles: `OfflineCPA/frontend/src/shared/theme.css`.
- Path, header and sheet: `OfflineCPA/frontend/src/shell/Shell.tsx`.
- Path steps: `OfflineCPA/frontend/src/shell/steps.ts`.
