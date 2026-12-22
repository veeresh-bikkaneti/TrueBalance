---
checked:
  site/roadmap/package.json: d6d234210574407a42b6081592d54175b0776c6e
  site/roadmap/src/data/stops.ts: c722605d21a987690b88d634a1d067189b89d609
  site/roadmap/src/App.tsx: 5ee1b147d6746b15dfba03f5acc1f388c467205c
  site/roadmap/tests/stops.test.ts: f04f4191256e6ab52ccf91788ff0e82c733bc16d
  site/roadmap/src/ui/InfoPanel.tsx: db59cc759d74a981af383c094048d3ec5ab1b060
  site/roadmap/src/content/mission.json: 6550e1f350a467e7fe0b25f0cf5f2350f83c0a3f
  site/roadmap/src/styles.css: 2c72612dee35e4a444cb7e9a6beaff3d9c32c4ac
  site/roadmap/src/scene/camera.ts: db38e0f645df1fb9e5da8f0cfc350cc82a009150
  site/roadmap/src/scene/Scene.tsx: 335561b813095b456ec604ac38eabcbb0bc90084
  site/roadmap/tests/camera.test.ts: 19d1001c79ed644f6fd3bfc915645d47722cc3c8
  site/roadmap/src/data/parseBacklog.ts: cc1ded30d173729388e9a943168adb7fcfa5b67b
  .github/workflows/ci.yml: 33bb74cbb0968f831deac0a960a9b95cb9d48276
  site/roadmap/src/ui/RoadFallback.tsx: b6353929d745a9e745b6d092d6d33b310fa0afa1
  site/roadmap/vite.config.ts: 569f41775e1b0a77da6b9011b446b5d195b9b9c8
  site/roadmap/src/styles.css: 2c72612dee35e4a444cb7e9a6beaff3d9c32c4ac
  docs/index.html: a8182033f2db4e863406e23f85ddd8a01b83d222
---
# Roadmap site

The published roadmap page: the project told as one road, walked from the values and mission to the final destination. It is a separate npm package, `site/roadmap/`, so the Windows app's frontend is untouched (repo: site/roadmap/package.json#L1-L32). React, Vite and three with `@react-three/fiber` and `@react-three/drei`, all MIT (repo: site/roadmap/package.json#L18-L24).

## The story the road tells, in order

The road walks the owner's pyramid from the ground up (repo: site/roadmap/src/data/stops.ts#L33): **Values and Mission** at the start, **what works today** as plain-words feature stops, each with a one-line benefit and a small drawn screen thumbnail (repo: site/roadmap/src/data/stops.ts#L36-L44), **big milestones** — one per release, oldest first, each with its real release date and a plain-words summary of what it brought (repo: site/roadmap/src/data/stops.ts#L131-L143), **what's next** as waves worded as goals ("Your CPA packet, complete", repo: site/roadmap/src/data/stops.ts#L147-L172), the **Vision**, and at the far end the **final destination**: the tentative delivery date plus a forecast from the current pace. The destination is the dramatic reveal.

## Product view and Tech view

Two audiences read one page (repo: site/roadmap/src/App.tsx#L60-L79). **Product view** (the default) shows plain words only: no ticket IDs, no FT- numbers, no row counts anywhere on the road (repo: site/roadmap/tests/stops.test.ts#L40-L44). **Tech view** is the same road with the detail back: the board meter with its row counts (repo: site/roadmap/src/App.tsx#L80-L88), and the ticket plates with their done states in the reading panel (repo: site/roadmap/src/ui/InfoPanel.tsx#L50). The plates travel on the stops but only Tech view renders them (repo: site/roadmap/src/data/stops.ts#L166-L171).

## The final destination

`destinationOf` reads two fields from the one editable file: `targetDate` and `targetLabel` (repo: site/roadmap/src/content/mission.json#L73-L74). An empty `targetDate` shows **"Date to be set"**; a set one shows **"Tentative: <date>"**, printed as the owner wrote it, never invented or reformatted into something they did not write (repo: site/roadmap/src/data/stops.ts#L76-L82). Beside it a forecast from the current pace — closed rows per week between the first dated release and now, rolled to a whole month — always labelled "A forecast, not a promise" (repo: site/roadmap/src/data/stops.ts#L84-L96). The destination stop carries the vision line and the date, and the panel reveals both word by word (repo: site/roadmap/src/ui/InfoPanel.tsx#L7-L15); `prefers-reduced-motion` gets the same words with no animation (repo: site/roadmap/src/styles.css#L310-L313). In 3D the camera pulls back to its maximum distance at the destination (repo: site/roadmap/src/scene/camera.ts#L24-L27) and a warm lamp rises over the gate once the walker settles there (repo: site/roadmap/src/scene/Scene.tsx#L39-L61).

## Layers

The page is three layers with no logic in the shell:

| Layer | File | What it owns |
| --- | --- | --- |
| Shell | `src/App.tsx` | masthead, the view toggle, choosing 3D or the 2D list, the panel and the map strip (repo: site/roadmap/src/App.tsx#L26-L56) |
| Scene | `src/scene/Scene.tsx` | the canvas, the road, the signposts, the destination lamp and the camera rig (repo: site/roadmap/src/scene/Scene.tsx#L64-L114) |
| Parts | `src/scene/Road.tsx`, `Signpost.tsx`, `Mascot.tsx`, `CameraRig.tsx`, `camera.ts`, `curve.ts`, `paint.ts` | one small component each |

The camera goal is pure math in `src/scene/camera.ts` (`cameraPose`), shared by `CameraRig.tsx` and the tests: while walking it sits behind and above the walker looking down the road, and at a stop it stays behind the walker, clamped to sit above the road deck (2–4.4 units) and a fixed distance band (3.5–8.2) from the walker, with the look point between walker and board so both stay in frame (repo: site/roadmap/src/scene/camera.ts#L41-L73). `tests/camera.test.ts` walks every stop of the real board and asserts the deck and in-frame rules (repo: site/roadmap/tests/camera.test.ts#L26-L52).

The walk position lives in one store, `src/state/walk.ts`, and `src/state/controls.ts` binds pointer, wheel, touch and key input to it. The scene reads the position; it does not own input (repo: site/roadmap/src/App.tsx#L30-L38).

## Where the stops come from

Nothing is hardcoded. `useRoad` fetches `../backlog/backlog.md` and `../CHANGELOG.md` relative to the page and hands the text to `parseBacklog.ts`, which reads the Roadmap table and the `- [ ] ID | ...` rows (repo: site/roadmap/src/data/parseBacklog.ts#L1-L102). `stops.ts` turns the board, `content/mission.json` and the releases into the ordered list of stops (repo: site/roadmap/src/data/stops.ts#L102-L183). Release dates come from the release data, never typed by hand; the plain-words highlight per release is editable content (repo: site/roadmap/src/content/mission.json#L56-L60).

Because the page reads the board at runtime, checking a row off on the board changes the page with no rebuild. The built page is still committed under `docs/roadmap/`, so CI rebuilds it and fails when the committed build differs from its source (repo: .github/workflows/ci.yml#L44-L61).

## Mission, values, features and the date

The wording is data, not code: `src/content/mission.json` holds the mission, the four values, the **works today** features with their benefit lines, the per-release highlights, the wave goals, the vision, and `targetDate`/`targetLabel`, plus a note that the file is the owner's to edit (repo: site/roadmap/src/content/mission.json#L1-L75).

## 2D fallback

`prefers-reduced-motion` or a browser without WebGL gets `RoadFallback.tsx`: the same stops as a plain vertical list, real DOM text and a focus order that follows the road, with the destination calm and still (repo: site/roadmap/src/ui/RoadFallback.tsx#L1-L34). The shell decides once, from `matchMedia` and a canvas probe, and also offers the list as a button in 3D (repo: site/roadmap/src/App.tsx#L16-L24).

## Build and run

```bash
cd site/roadmap
npm install
npm run dev     # port 5177, serves the repo's backlog file too
npm test        # vitest: parser, stops, fallback
npm run build   # writes ../../docs/roadmap/
```

`npm run build` writes into `docs/roadmap/` and empties it first (repo: site/roadmap/vite.config.ts#L44-L50). A dev-only plugin serves `backlog/backlog.md` and `CHANGELOG.md` from the repo so dev and the published page read the same files (repo: site/roadmap/vite.config.ts#L14-L30), and the build bundles the repo's CHANGELOG.md next to the published page, so release dates survive offline where the live fetch of the releases endpoint is planned to replace the fallback (repo: site/roadmap/vite.config.ts#L32-L43).

The Pages site's Roadmap tab links the road page and keeps its wave table below (repo: docs/index.html#L321-L326).
