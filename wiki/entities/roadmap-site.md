---
checked:
  site/roadmap/vite.config.ts: 4d0cd5ac50a8ba1b76ad23b7e800bff7d891b4dc
  site/roadmap/package.json: d6d234210574407a42b6081592d54175b0776c6e
  site/roadmap/src/shell/shell.tsx: 428b8742766068ffb6525e10ce929e30b1bf5b3a
  docs/shared/header.js: 1eb3a602c12b196e5a986f848805822e8f8cdc8c
  docs/index.html: bbbfb2fd8b461df942d26efcb7e8c56522fbc42d
  site/roadmap/src/data/loadSite.ts: 3ca98012f83ffd590ce443ba9cdc147e9b977807
  site/roadmap/src/data/parseBacklog.ts: 7c1eb7229bfc69dafccd18f8a629a08671c8b26e
  site/roadmap/src/data/features.ts: 5ab28d0d8fc6d3bcc4b7973bfc987a531ede2e2c
  site/roadmap/src/content/mission.json: 7067e24052e770b198c25193de40b1207c41341e
  .github/workflows/ci.yml: 33bb74cbb0968f831deac0a960a9b95cb9d48276
  site/roadmap/src/pages/home.tsx: d210a5e30bdc5747cacf7c879e3097acefb546f8
  site/roadmap/src/pages/board.tsx: 352ea975780f9dee016723ac66c93e4019477d56
  site/roadmap/src/pages/featuremap.tsx: a63244e5551b7ce38fc35863cde4a6513a7dfa00
  site/roadmap/src/pages/demos.tsx: f885be8d01fde47766c16b3fa73380d26960fc55
  site/roadmap/src/pages/road.tsx: f6e4fb9a8fc0a480a0dc7a87b92c5e891d21df05
  site/roadmap/tests/pages.test.tsx: 87403bb41df673f2c5162a4e9f00ba8c54a4d6fd
  site/roadmap/src/data/stops.ts: 7dd7941d984ff9bff7e4922560e5430bbee930db
  site/roadmap/src/ui/InfoPanel.tsx: 049004649eb7fa689f95ea11ca5f9d9721a9cb61
  site/roadmap/src/styles.css: ab533c3a40213dee4348f9b6caee3676f963d5f7
  site/roadmap/src/scene/camera.ts: db38e0f645df1fb9e5da8f0cfc350cc82a009150
  site/roadmap/src/scene/Scene.tsx: 335561b813095b456ec604ac38eabcbb0bc90084
  site/roadmap/src/ui/RoadFallback.tsx: b6353929d745a9e745b6d092d6d33b310fa0afa1
  site/roadmap/tests/camera.test.ts: 19d1001c79ed644f6fd3bfc915645d47722cc3c8
---
# Roadmap site

The Pages site is one React app (`site/roadmap/`) with five entries sharing one shell: `index.html` (Home), `board.html` (Board), `map.html` (Feature map), `demos.html` (Screens) and `road.html` (the road). Vite builds them side by side into `docs/roadmap/` (repo: site/roadmap/vite.config.ts#L44-L58). React, Vite and three with `@react-three/fiber` and `@react-three/drei`, all MIT (repo: site/roadmap/package.json#L18-L24).

## One shell, one header, one theme

`src/shell/shell.tsx` owns the header every page renders (brand, the same nav with the active mark, and the Product/Tech view toggle) plus the footer that stamps where the data came from and when (repo: site/roadmap/src/shell/shell.tsx#L36-L96). The view state is a context with a localStorage memory, guarded so a blocked storage loses only the memory (repo: site/roadmap/src/shell/shell.tsx#L16-L34). The theme lives in `src/styles.css` as CSS variables; the screen demos (plain HTML, no build step) wear the same header through `docs/shared/site.css` and `docs/shared/header.js`, which inject the brand and nav and wait for the body, because the demos are headless HTML (repo: docs/shared/header.js#L1-L34). The old board page `docs/index.html` is now a redirect to `/roadmap/`, so old links keep working (repo: docs/index.html#L1-L13).

## One shared data module

Pages never call GitHub directly. `src/data/loadSite.ts` reads the board file on main, the releases endpoint and the pulls endpoint — unauthenticated, no token anywhere in the page; unauthenticated GitHub REST allows 60 requests per hour per IP (source: https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api). `fetchText`/`fetchJson` cache in sessionStorage with a 15-minute TTL plus ETag revalidation, read the rate-limit situation from the response, and fall back — to the stale entry first, then to the copies bundled at build time next to the page (`../backlog/backlog.md`, `../CHANGELOG.md`); the shell stamps "as of" from whichever source answered (repo: site/roadmap/src/data/loadSite.ts#L66-L136). The outside world is one `Io` interface (fetch, storage, clock), so the tests stand in for the network and the clock (repo: site/roadmap/src/data/loadSite.ts#L39-L63; repo: site/roadmap/tests/loadSite.test.ts#L28-L99). The board, the epics table, the Demo screens table, the wave chunks and every row's evidence column with its PR numbers are parsed in `parseBacklog.ts` (repo: site/roadmap/src/data/parseBacklog.ts#L1-L146). The feature roll-up — which rows build which visitor-facing feature, shipped vs coming — lives in `features.ts` (repo: site/roadmap/src/data/features.ts#L1-L32) with the row lists as editable data in `content/mission.json` (repo: site/roadmap/src/content/mission.json#L29-L81).

Because the pages read the board at runtime, checking a row off changes the site with no rebuild. The built app is committed under `docs/roadmap/`, and CI rebuilds it and fails when the committed build differs from its source (repo: .github/workflows/ci.yml#L44-L61).

## The pages

| Page | Product view | Tech view |
| --- | --- | --- |
| Home (repo: site/roadmap/src/pages/home.tsx#L1-L111) | the mission, what works today with thumbnails, the latest release, the destination ahead | — (Product only) |
| Board (repo: site/roadmap/src/pages/board.tsx#L1-L318) | plain words: features, releases, what's next, percent to the goal, never an ID (repo: site/roadmap/src/pages/board.tsx#L54-L104) | the working board: five status columns, filters, the backlog with each row's PR link and merge commit, and the open pulls (repo: site/roadmap/src/pages/board.tsx#L107-L309) |
| Feature map (repo: site/roadmap/src/pages/featuremap.tsx#L1-L103) | shipped vs coming, plain words | the tickets behind each feature, each linked to its PR |
| Screens (repo: site/roadmap/src/pages/demos.tsx#L1-L118) | — (names tickets by nature) | the approved mockups and the story map, read from the Demo screens table |
| Road (repo: site/roadmap/src/pages/road.tsx#L1-L111) | the walk, below | the walk with the plates back in the panel |

The product purity is enforced where it can be tested: the page tests render Home, Board and the Feature map in Product view and assert no `FT-`/`BG-`/`TD-` id and no row count appears, then flip to Tech view and assert they do (repo: site/roadmap/tests/pages.test.tsx#L57-L107).

## The road, in order

The road walks the owner's pyramid from the ground up (repo: site/roadmap/src/data/stops.ts#L33): **Values and Mission** at the start, **what works today** as plain-words feature stops, each with a one-line benefit and a drawn screen thumbnail (repo: site/roadmap/src/data/stops.ts#L36-L44), **big milestones** — one per release, oldest first, each with its real release date and a plain-words summary of what it brought (repo: site/roadmap/src/data/stops.ts#L131-L143), **what's next** as waves worded as goals (repo: site/roadmap/src/data/stops.ts#L147-L178), the **Vision**, and at the far end the **final destination**. The destination is the dramatic reveal.

## The final destination

`destinationOf` reads two fields from the one editable file: `targetDate` and `targetLabel` (repo: site/roadmap/src/content/mission.json#L78-L79). An empty `targetDate` shows **"Date to be set"**; a set one shows **"Tentative: <date>"**, printed as the owner wrote it, never invented or reformatted into something they did not write (repo: site/roadmap/src/data/stops.ts#L76-L82). Beside it a forecast from the current pace — closed rows per week between the first dated release and now, rolled to a whole month — always labelled "A forecast, not a promise" (repo: site/roadmap/src/data/stops.ts#L84-L96). The destination stop carries the vision line and the date, and the panel reveals both word by word (repo: site/roadmap/src/ui/InfoPanel.tsx#L7-L15); `prefers-reduced-motion` gets the same words with no animation (repo: site/roadmap/src/styles.css#L310-L313). In 3D the camera pulls back to its maximum distance at the destination (repo: site/roadmap/src/scene/camera.ts#L24-L27) and a warm lamp rises over the gate once the walker settles there (repo: site/roadmap/src/scene/Scene.tsx#L39-L61).

## The 2D fallback and the camera

`prefers-reduced-motion` or a browser without WebGL gets `RoadFallback.tsx`: the same stops as a plain vertical list, real DOM text, the destination calm and still (repo: site/roadmap/src/ui/RoadFallback.tsx#L1-L36). The page decides once, from `matchMedia` and a canvas probe, and also offers the list as a button in 3D (repo: site/roadmap/src/pages/road.tsx#L18-L19). The camera goal is pure math in `src/scene/camera.ts` (`cameraPose`): behind and above the walker while walking, clamped above the road deck (2–4.4 units) and inside a fixed distance band (3.5–8.2) while reading, pulled to the maximum at the destination (repo: site/roadmap/src/scene/camera.ts#L41-L73). `tests/camera.test.ts` walks every stop of the real board and asserts the deck and in-frame rules (repo: site/roadmap/tests/camera.test.ts#L26-L52).

## Build and run

```bash
cd site/roadmap
npm install
npm run dev     # port 5177, serves the repo's backlog file too
npm test        # vitest: parser, stops, loader, pages, camera, fallback
npm run build   # writes ../../docs/roadmap/
```

The build empties `docs/roadmap/` first, and bundles the repo's CHANGELOG.md next to the published page so release dates survive when GitHub is limited or offline (repo: site/roadmap/vite.config.ts#L32-L43). A dev-only plugin serves `backlog/backlog.md` and `CHANGELOG.md` from the repo so dev and the published page read the same text (repo: site/roadmap/vite.config.ts#L14-L30).
