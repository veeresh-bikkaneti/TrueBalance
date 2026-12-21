---
checked:
  site/roadmap/package.json: d6d234210574407a42b6081592d54175b0776c6e
  site/roadmap/vite.config.ts: 80d9f15773b7ceaa992d56f9b19e96f1a51e3db1
  site/roadmap/src/App.tsx: 6573d4443ad48762fb14df833fcbc0546232183e
  site/roadmap/src/data/parseBacklog.ts: cc1ded30d173729388e9a943168adb7fcfa5b67b
  site/roadmap/src/data/stops.ts: 3e3ebfe8b1f20230124db67338aa66f6efbb0b38
  site/roadmap/src/scene/Scene.tsx: 474ba25fabbb5a59789af4c6a2c4f0992182c2c8
  site/roadmap/src/ui/RoadFallback.tsx: 9d021837a853ce329a1afad8d5fc9fe689379959
  site/roadmap/src/content/mission.json: 2eb45ca0e5938384c06642e77ea5710df29887c7
  .github/workflows/ci.yml: 33bb74cbb0968f831deac0a960a9b95cb9d48276
  docs/index.html: a8182033f2db4e863406e23f85ddd8a01b83d222
---
# Roadmap site

The published roadmap page: the backlog drawn as a winding road on pillars, with a walker that moves along it. It is a separate npm package, `site/roadmap/`, so the Windows app's frontend is untouched (repo: site/roadmap/package.json#L1-L32). React, Vite and three with `@react-three/fiber` and `@react-three/drei`, all MIT (repo: site/roadmap/package.json#L18-L24).

## Layers

The page is three layers with no logic in the shell:

| Layer | File | What it owns |
| --- | --- | --- |
| Shell | `src/App.tsx` | masthead, the progress meter, choosing 3D or the 2D list, the panel and the map strip (repo: site/roadmap/src/App.tsx#L24-L48) |
| Scene | `src/scene/Scene.tsx` | the canvas, the road, the signposts, the boards and the camera rig (repo: site/roadmap/src/scene/Scene.tsx#L1-L61) |
| Parts | `src/scene/Road.tsx`, `Signpost.tsx`, `MilestoneBoard.tsx`, `Mascot.tsx`, `CameraRig.tsx`, `curve.ts`, `paint.ts` | one small component each |

The walk position lives in one store, `src/state/walk.ts`, and `src/state/controls.ts` binds pointer, wheel, touch and key input to it. The scene reads the position; it does not own input (repo: site/roadmap/src/App.tsx#L34-L38).

## Where the stops come from

Nothing is hardcoded. `useRoad` fetches `../backlog/backlog.md` and `../CHANGELOG.md` relative to the page and hands the text to `parseBacklog.ts`, which reads the Roadmap table and the `- [ ] ID | ...` rows (repo: site/roadmap/src/data/parseBacklog.ts#L1-L102). `stops.ts` turns the board plus `content/mission.json` into the ordered list of stops: mission, the values, one stop per wave chunk, the QA gates, the vision (repo: site/roadmap/src/data/stops.ts#L1-L119).

Because the page reads the board at runtime, checking a row off on the board changes the page with no rebuild. The built page is still committed under `docs/roadmap/`, so CI rebuilds it and fails when the committed build differs from its source (repo: .github/workflows/ci.yml#L44-L61).

## Mission, values and vision

The wording is data, not code: `src/content/mission.json` holds the mission, four values and the vision, plus a note that they are a draft for the owner to edit (repo: site/roadmap/src/content/mission.json#L1-L30).

## 2D fallback

`prefers-reduced-motion` or a browser without WebGL gets `RoadFallback.tsx`: the same stops as a plain vertical list with the same plates, real DOM text and a focus order that follows the road (repo: site/roadmap/src/ui/RoadFallback.tsx#L1-L28). The shell decides once, from `matchMedia` and a canvas probe, and also offers the list as a button in 3D (repo: site/roadmap/src/App.tsx#L16-L24).

## Build and run

```bash
cd site/roadmap
npm install
npm run dev     # port 5177, serves the repo's backlog file too
npm test        # vitest: parser, stops, fallback
npm run build   # writes ../../docs/roadmap/
```

`npm run build` writes into `docs/roadmap/` and empties it first (repo: site/roadmap/vite.config.ts#L34-L40). A dev-only plugin serves `backlog/backlog.md` and `CHANGELOG.md` from the repo so dev and the published page read the same files (repo: site/roadmap/vite.config.ts#L14-L31).

The Pages site's Roadmap tab links the road page and keeps its wave table below (repo: docs/index.html#L321-L326).
