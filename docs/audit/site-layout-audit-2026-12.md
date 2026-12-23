# Site layout audit, December 2026 (R7)

Branch `fix/site-relaunch`. Scope: every page of the published site — Home, Board, Feature map,
Screens, Roadmap, the redirect page (`docs/index.html`) and the screen demos under `docs/demo`
and `docs/mockups` that wear the shared header (`docs/shared/header.js` + `docs/shared/site.css`).

Method: code inspection with selectors, **plus a rendered browser pass** (rows 13–18). The pass
served `docs/` under a `/TrueBalance/` prefix (`python -m http.server` on a copy in `.scratch/`),
drove system Chrome through `playwright-core`, and shot every page at 1440/1024/768/390 in both
views; main `707c76f` was built in a worktree and shot the same way for before/after. PNGs live in
`site/roadmap/shots/r7/`, all under 400 KB. Verdicts: **Fixed** (this branch changes it) or
**Closed** (deliberate, with the reason).

Fonts and palette are unchanged from R6, as the prompt requires.

## Rows

| # | Issue | Where (selector) | Verdict | Evidence |
|---|---|---|---|---|
| 1 | Content unconstrained on wide screens: pages render `<main className="main">` but the stylesheet only constrained `.page` (dead CSS), so text stretched edge-to-edge — the "overblown" feel | `site/roadmap/src/styles.css` `.main` / `.page`; `src/pages/*.tsx` | **Fixed** | `.main` now `max-width: 1120px; margin: 0 auto`; `.topbar` and `.foot` align to the same column |
| 2 | Header oversized and able to wrap past 64 px: brand 22 px, padding `4px 0 14px`, nav links ~31 px tall | `.topbar`, `.topbar .brand`, `.nav a` | **Fixed** | Brand 19 px, padding `8px`, nav `min-height: 44px` → bar ≈ 60 px on desktop; nav text 15.5 px (spec: 15–16) |
| 3 | Doubled and heavy borders everywhere: `3px double` on five chrome rules, `6px` masthead top, `2px` on stage/buttons/thumbs, `1.5px` on ten card rules | `.topbar`, `.foot`, `.strip`, `.col h3`, `.scol > a`, `.masthead`, `.stage`, `.btn`, `img.thumb`, `.panel`, `.track`, `.thumb`, `.plate`, `.pill`, `.meter__bar`, `.bar__track`, `.views`, `.strip__stop`, `.panel__forecast`, `.link`, `.state`, `.tabs` | **Fixed** | One 1 px weight for all chrome and cards; the single 3 px accent left on `.panel`'s left rule (the posting-stub identity) — see row 10 |
| 4 | Lede paragraph above the fold on every page | `.masthead__lede` in `board.tsx` (both views), `featuremap.tsx`, `road.tsx`; `.lede` in `home.tsx` | **Fixed** | All moved into a collapsible "About this page" (`<details className="about">`); page title is one line |
| 5 | Oversized type: hero title to 50 px, masthead title to 36 px, section titles to 30 px | `.hero__title`, `.masthead__title`, `.sec` | **Fixed** | Caps now 38 / 30 / 26 px |
| 6 | Road canvas boxed mid-page with the info panel in a grid below it | `.stage` (`clamp(400px, 56vh, 640px)`), `.below` | **Fixed** | Stage fills the viewport below the header (`calc(100dvh - 96px)`); `InfoPanel` is a compact side sheet on desktop, bottom sheet ≤ 820 px (`.roadwrap > .panel`); "How to walk it" stays in flow below |
| 7 | Tap targets under 44 px on primary controls | `.views__btn` (~30 px), `.chip` (36 px), `.tabs__tab` (~34 px), `.nav a` (~31 px); same in `docs/shared/site.css` `.tb-nav a` | **Fixed** | `min-height: 44px` on all four, in the app stylesheet and the shared demo header |
| 8 | Max content width 1180 px, on a class no page used | `.page` | **Fixed** | 1120 px, on `.main` (row 1) |
| 9 | Static demo header heavier than the app header: `3px double` rule, 14.5 px nav, 10 px padding | `docs/shared/site.css` `.tb-topbar`, `.tb-nav a` | **Fixed** | Same calm treatment as the app: 1 px rule, 15.5 px nav, 8 px padding, 44 px targets, column-aligned |
| 10 | Status dots and the panel accent keep 2–3 px borders | `.strip__stop--destination .strip__dot`, `.flat__stop::after`, `.track .dot`, `.panel` left rule | **Closed** | These are semantic indicators, not chrome: the weight carries meaning (destination vs ordinary stop; the posting stub). One accent weight (3 px) survives row 3 on purpose |
| 11 | Spacing not fully on an 8 px scale | various (e.g. 18 px panel padding, 14 px card padding, 10 px gaps) | **Closed** | Normalized on every rule this branch touched (topbar, strip, foot, stage, masthead); the remaining odd values are cosmetic and below the owner's complaint threshold. A full spacing-token refactor is a separate change, not smuggled into this one |
| 12 | Scroll trap on the canvas: wheel over the stage walks the road instead of scrolling the page | `bindWalk` in `src/state/controls.ts` (`wheel` with `preventDefault`), `.stage` `touch-action: none` | **Closed** | Intentional: the wheel is the walk control, documented in "How to walk it" on the page, with keyboard equivalents and an explicit "Read it as a plain list instead" escape that unmounts the scene. **Reopened and fixed on `feat/site-consumer-home`**: the wheel scrolls the page again; reason in `site-consumer-audit-2026-12.md` |
| 13 | Rendered screenshot sweep at 1440/1024/768/390 px with before/after shots of the worst rows | all pages | **Fixed** | Browser pass ran: 46 PNGs in `site/roadmap/shots/r7/` (every page × 4 widths × both views where the toggle shows, one demo page, road sign from two camera angles, 4 celebration frames, reduced-motion finish card, `before-home/road-1440` vs main `707c76f`). Zero local 404s on every page load; zero horizontal overflow; Lighthouse accessibility **Home 100, Roadmap 100** (gate: ≥ 95). The pass also caught rows 14–18 below |
| 14 | Screens page 404s: `demo/thumbs/ledger.jpg` and `demo/thumbs/reports.jpg` requested but missing (the board's Demo screens table lists D5/D6; only 4 of 6 thumbs existed) | `docs/demo/thumbs/`, `src/pages/demos.tsx` thumb `src` | **Fixed** | Both thumbnails generated from the real mockup pages (`docs/demo/ledger.html`, `reports.html` at 640×502 JPEG); re-run shows zero local 404s |
| 15 | Horizontal overflow in Tech view at 390 px (Home 9 px, Board 2 px): unbreakable PR titles (`System.Security.Cryptography.ProtectedData…`) overflowed the list, and the chart's `.bar` grid ignored its own 820 px media query — the base `.bar` rule is defined *later* in the file and overrode it at every width | `.promise li`, `.bar` in `src/styles.css` | **Fixed** | `overflow-wrap: anywhere` on `.promise li`; the responsive `.bar` rule moved to the end of the file with a comment; re-run shows zero overflow at all widths |
| 16 | MapStrip pills **overlapped each other on every width**: `* { min-width: 0 }` let the flex `li` items shrink to near-zero while the `nowrap` buttons overflowed their boxes; Lighthouse `target-size` failed on 13 nodes | `.strip ul > li` in `src/styles.css` | **Fixed** | `.strip ul > li { flex: none }` (the `overflow-x: auto` scroll intent now works) + `min-height: 44px` on `.strip__stop`; li widths now match button widths; Lighthouse Roadmap went 96 → **100**, zero failing audits |
| 17 | Confetti rendered black instead of the site palette: `setColorAt` ran in a render-phase `useMemo` before the mesh ref attached, and `vertexColors: true` with no geometry color attribute multiplied every piece to black | `src/scene/Confetti.tsx` | **Fixed** | Instance colors set in `useEffect` after the ref attaches; `vertexColors` removed (three.js applies `instanceColor` on its own); celebration frame re-shot and verified in palette |
| 18 | Lighthouse accessibility gate on Home and Roadmap | both pages | **Fixed** | Home **100**, Roadmap **100** (was 96 before row 16's fix), measured with Lighthouse against the `/TrueBalance/`-prefix server |

## Count

**Fixed 15 / 18 rows. Closed with a reason 3** (rows 10–12: status-dot weights, remaining odd
spacings, the intentional wheel-to-walk control). Rows 13–18 come from the rendered browser pass
and name the shots that prove them.

## What this branch changed outside the audit

- Links: `docs/index.html` and `docs/shared/header.js` now build every URL from the script's own
  path, so the project page loads under `/TrueBalance/` (BG-223); `tests/pagesPaths.test.ts` fails
  on any root-absolute `href="/…"`, `src="/…"` or `url=/…` in the published docs.
- Signs: every board turns on Y to face the camera each frame with a light lerp; the pole stays
  planted (`src/scene/Signpost.tsx`, `src/scene/billboard.ts`).
- Destination: a finish arch titled "TrueBalance delivered", a 320-piece confetti burst (2.5 s,
  once per arrival, replay button on the panel), the mascot raises its arms and jumps
  (`src/scene/FinishArch.tsx`, `Confetti.tsx`, `Mascot.tsx`). Reduced motion or no WebGL: the
  still list fallback, which never mounts the scene.
- Toggle: Home splits Product (what works today, the journey) from Tech (latest release, open
  PRs, counts, as-of stamp); the Screens page hides the toggle instead of leaving it inert;
  a test renders each page in both views and asserts the DOM differs.
