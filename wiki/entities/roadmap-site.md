---
checked:
  site/roadmap/vite.config.ts: 4d0cd5ac50a8ba1b76ad23b7e800bff7d891b4dc
  site/roadmap/package.json: d6d234210574407a42b6081592d54175b0776c6e
  site/roadmap/src/shell/shell.tsx: 428b8742766068ffb6525e10ce929e30b1bf5b3a
  docs/shared/header.js: 6a366df2be0ec2c188e72c545498f7f4f86d15e8
  docs/index.html: fbea1447f39aaab7122ed55b0cb7ad4aad9626c2
  site/roadmap/src/data/loadSite.ts: c3c9b4bc414d12518b786c4e893ec0552918a3c2
  site/roadmap/src/data/parseBacklog.ts: f73921f4e0fe1d9702f143dd53eb628a36ff301b
  site/roadmap/src/data/boardChart.ts: 933b77fb9dad4cd0f91f89e4d7651b70a7638ef6
  site/roadmap/tests/boardChart.test.ts: c0769fbe8220363a09085fc4b687270ce2516d90
  site/roadmap/src/data/features.ts: 5ab28d0d8fc6d3bcc4b7973bfc987a531ede2e2c
  site/roadmap/src/content/mission.json: 7067e24052e770b198c25193de40b1207c41341e
  .github/workflows/ci.yml: 14f8a060a517c1ac1d31ae6b552dfafa6dd1742e
  site/roadmap/src/pages/home.tsx: d210a5e30bdc5747cacf7c879e3097acefb546f8
  site/roadmap/src/pages/board.tsx: 0f95f142f848e3e4c907b03273d9e95e1942a3e0
  site/roadmap/src/pages/featuremap.tsx: a63244e5551b7ce38fc35863cde4a6513a7dfa00
  site/roadmap/src/pages/demos.tsx: f885be8d01fde47766c16b3fa73380d26960fc55
  site/roadmap/src/pages/road.tsx: f6e4fb9a8fc0a480a0dc7a87b92c5e891d21df05
  site/roadmap/tests/pages.test.tsx: 5f0072b63a2476836ff250dc03cf6de272ac031b
  site/roadmap/src/data/stops.ts: 7dd7941d984ff9bff7e4922560e5430bbee930db
  site/roadmap/src/ui/InfoPanel.tsx: 049004649eb7fa689f95ea11ca5f9d9721a9cb61
  site/roadmap/src/styles.css: 6f5e02c6bce2f8753d90a9c9af5b344acd358f30
  site/roadmap/src/scene/camera.ts: db38e0f645df1fb9e5da8f0cfc350cc82a009150
  site/roadmap/src/scene/Scene.tsx: 335561b813095b456ec604ac38eabcbb0bc90084
  site/roadmap/src/ui/RoadFallback.tsx: b6353929d745a9e745b6d092d6d33b310fa0afa1
  .github/workflows/pages.yml: 78535a66bd8c2de525cd38f13ea204bfd988a424
  site/roadmap/tests/pagesPaths.test.ts: 77c5f7629ac56fcf06bdbe7bfd21eb44525169eb
  docs/backlog/backlog.md: f234cabd86abf36d8b04252bea98d9c5e631a00f
  site/roadmap/tests/camera.test.ts: 19d1001c79ed644f6fd3bfc915645d47722cc3c8
---
# Roadmap site

The Pages site is one React app (`site/roadmap/`) with five entries sharing one shell: `index.html` (Home), `board.html` (Board), `map.html` (Feature map), `demos.html` (Screens) and `road.html` (the road). Vite builds them side by side into `docs/roadmap/` (repo: site/roadmap/vite.config.ts#L44-L58). React, Vite and three with `@react-three/fiber` and `@react-three/drei`, all MIT (repo: site/roadmap/package.json#L18-L24).

## One shell, one header, one theme

`src/shell/shell.tsx` owns the header every page renders (brand, the same nav with the active mark, and the Product/Tech view toggle) plus the footer that stamps where the data came from and when (repo: site/roadmap/src/shell/shell.tsx#L36-L96). The view state is a context with a localStorage memory, guarded so a blocked storage loses only the memory (repo: site/roadmap/src/shell/shell.tsx#L16-L34). The theme lives in `src/styles.css` as CSS variables; the screen demos (plain HTML, no build step) wear the same header through `docs/shared/site.css` and `docs/shared/header.js`, which inject the brand and nav and wait for the body, because the demos are headless HTML (repo: docs/shared/header.js#L1-L34). The old board page `docs/index.html` is now a redirect to `/roadmap/`, so old links keep working (repo: docs/index.html#L1-L13).

## One shared data module

Pages never call GitHub directly. `src/data/loadSite.ts` reads the board file on main, the releases endpoint and the pulls endpoint — unauthenticated, no token anywhere in the page; unauthenticated GitHub REST allows 60 requests per hour per IP (source: https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api). `fetchText`/`fetchJson` cache in sessionStorage with a 15-minute TTL plus ETag revalidation and fall back — to the stale entry first, then to the copies bundled at build time next to the page (`../backlog/backlog.md`, `../CHANGELOG.md`); the shell stamps "as of" from whichever source answered. A response reporting `x-ratelimit-remaining: 0` closes the gate until its `x-ratelimit-reset`, and every read inside that window serves the cached or bundled copy without touching the network, so a spent budget never turns into a burst of refusals (repo: site/roadmap/src/data/loadSite.ts#L78-L150). The outside world is one `Io` interface (fetch, storage, clock), so the tests stand in for the network and the clock (repo: site/roadmap/src/data/loadSite.ts#L54-L76; repo: site/roadmap/tests/loadSite.test.ts#L28-L146). The board, the epics table, the Demo screens table, the wave chunks and every row's evidence column with its PR numbers are parsed in `parseBacklog.ts` (repo: site/roadmap/src/data/parseBacklog.ts#L1-L158). The feature roll-up — which rows build which visitor-facing feature, shipped vs coming — lives in `features.ts` (repo: site/roadmap/src/data/features.ts#L1-L32) with the row lists as editable data in `content/mission.json` (repo: site/roadmap/src/content/mission.json#L29-L81).

## The board's own numbers

`src/data/boardChart.ts` turns the rows into bars, and no number on the Board page is typed in by hand: checking a row off moves the picture (repo: site/roadmap/src/data/boardChart.ts#L1-L90). Delivery is done over the rows *not* tagged `Plan: Later`, with the Later rows counted beside it instead of inside the bar; the kind bars (Features, Bugs, Tech debt) and the wave bars (Now, Wave 1–3, Owner decisions) stack done against open, and the open bugs are split by severity. A wave bar unions the tickets of its chunks, so a ticket named by two chunks of one wave counts once and a ticket named by two waves counts in both, exactly as the Roadmap table does. The counting rule — a checked box or a status of Done, `Plan: Later` for Later — is the rule `.agent/scripts/roadmap_counts.py` uses, and the test proves the two agree by importing that script's own `rows()` and `later_ids()` and comparing every count on the same `backlog.md` (repo: site/roadmap/tests/boardChart.test.ts#L1-L134).

Because the pages read the board at runtime, checking a row off changes the site with no rebuild. The built app is committed under `docs/roadmap/`, and CI rebuilds it and fails when the committed build differs from its source — the bundled `docs/CHANGELOG.md` is checked with it, so the fallback copy cannot drift from the root file (repo: .github/workflows/ci.yml#L57-L63).

## The pages

| Page | Product view | Tech view |
| --- | --- | --- |
| Home (repo: site/roadmap/src/pages/home.tsx#L1-L111) | the mission, what works today with thumbnails, the latest release, the destination ahead | — (Product only) |
| Board (repo: site/roadmap/src/pages/board.tsx#L1-L385) | plain words: features, releases, what's next, the Delivery bar with the Later count, never an ID (repo: site/roadmap/src/pages/board.tsx#L35-L110) | the working board: the kind and wave charts, five status columns, filters, the backlog with each row's PR link and merge commit, and the open pulls (repo: site/roadmap/src/pages/board.tsx#L122-L385) |
| Feature map (repo: site/roadmap/src/pages/featuremap.tsx#L1-L103) | shipped vs coming, plain words | the tickets behind each feature, each linked to its PR |
| Screens (repo: site/roadmap/src/pages/demos.tsx#L1-L118) | — (names tickets by nature) | the approved mockups and the story map, read from the Demo screens table |
| Road (repo: site/roadmap/src/pages/road.tsx#L1-L111) | the walk, below | the walk with the plates back in the panel |

The product purity is enforced where it can be tested: the page tests render Home, Board and the Feature map in Product view and assert no `FT-`/`BG-`/`TD-` id and no row count appears, then flip to Tech view and assert they, and the chart's numbers beside every bar, do (repo: site/roadmap/tests/pages.test.tsx#L34-L123).

## The road, in order

The road walks the owner's pyramid from the ground up (repo: site/roadmap/src/data/stops.ts#L33): **Values and Mission** at the start, **what works today** as plain-words feature stops, each with a one-line benefit and a drawn screen thumbnail (repo: site/roadmap/src/data/stops.ts#L36-L44), **big milestones** — one per release, oldest first, each with its real release date and a plain-words summary of what it brought (repo: site/roadmap/src/data/stops.ts#L131-L143), **what's next** as waves worded as goals (repo: site/roadmap/src/data/stops.ts#L147-L178), the **Vision**, and at the far end the **final destination**. The destination is the dramatic reveal.

## The final destination

`destinationOf` reads two fields from the one editable file: `targetDate` and `targetLabel` (repo: site/roadmap/src/content/mission.json#L78-L79). An empty `targetDate` shows **"Date to be set"**; a set one shows **"Tentative: <date>"**, printed as the owner wrote it, never invented or reformatted into something they did not write (repo: site/roadmap/src/data/stops.ts#L76-L82). Beside it a forecast from the current pace — closed rows per week between the first dated release and now, rolled to a whole month — always labelled "A forecast, not a promise" (repo: site/roadmap/src/data/stops.ts#L84-L96). The destination stop carries the vision line and the date, and the panel reveals both word by word (repo: site/roadmap/src/ui/InfoPanel.tsx#L7-L15); `prefers-reduced-motion` gets the same words with no animation (repo: site/roadmap/src/styles.css#L310-L313). In 3D the camera pulls back to its maximum distance at the destination (repo: site/roadmap/src/scene/camera.ts#L24-L27) and a warm lamp rises over the gate once the walker settles there (repo: site/roadmap/src/scene/Scene.tsx#L39-L61).

## The 2D fallback and the camera

`prefers-reduced-motion` or a browser without WebGL gets `RoadFallback.tsx`: the same stops as a plain vertical list, real DOM text, the destination calm and still (repo: site/roadmap/src/ui/RoadFallback.tsx#L1-L36). The page decides once, from `matchMedia` and a canvas probe, and also offers the list as a button in 3D (repo: site/roadmap/src/pages/road.tsx#L18-L19). The camera goal is pure math in `src/scene/camera.ts` (`cameraPose`): behind and above the walker while walking, clamped above the road deck (2–4.4 units) and inside a fixed distance band (3.5–8.2) while reading, pulled to the maximum at the destination (repo: site/roadmap/src/scene/camera.ts#L41-L73). `tests/camera.test.ts` walks every stop of the real board and asserts the deck and in-frame rules (repo: site/roadmap/tests/camera.test.ts#L26-L52).

## Links stay inside /TrueBalance/

The site is a GitHub *project* page: Pages publishes `docs/` (repo: .github/workflows/pages.yml#L24-L27) under `https://veeresh-bikkaneti.github.io/TrueBalance/`, so a root-absolute `/roadmap/...` resolves outside the site and 404s. `docs/index.html` therefore targets `roadmap/` relatively — meta refresh, canonical and the five links (repo: docs/index.html#L7-L11) — and `docs/shared/header.js` builds every brand and nav link from its own script URL, `document.currentScript.src` minus `shared/header.js` (repo: docs/shared/header.js#L8-L14), so it works on any prefix. `mark()` folds `index.html`, `.html` and the trailing slash on both sides before comparing, which is what lets the current page be marked under `/TrueBalance/` (repo: docs/shared/header.js#L15-L17). `site/roadmap/tests/pagesPaths.test.ts` fails on any root-absolute `href="/`, `src="/` or `url=/` in `docs/**/*.html` and `docs/shared/*.js`, ignoring `//` and `https://` (repo: site/roadmap/tests/pagesPaths.test.ts#L14-L22); it fails on `707c76f` and passes here, and the regression is row BG-223 (repo: docs/backlog/backlog.md#L251).

## Build and run

```bash
cd site/roadmap
npm install
npm run dev     # port 5177, serves the repo's backlog file too
npm test        # vitest: parser, stops, loader, pages, camera, fallback
npm run build   # writes ../../docs/roadmap/
```

The build empties `docs/roadmap/` first, and bundles the repo's CHANGELOG.md next to the published page so release dates survive when GitHub is limited or offline (repo: site/roadmap/vite.config.ts#L32-L43). A dev-only plugin serves `backlog/backlog.md` and `CHANGELOG.md` from the repo so dev and the published page read the same text (repo: site/roadmap/vite.config.ts#L14-L30).
