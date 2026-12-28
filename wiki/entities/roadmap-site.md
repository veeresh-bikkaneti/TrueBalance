---
checked:
  site/roadmap/src/pages/help.tsx: a5c6c70299b306ed7fe6dbc643bd7d0cd135743a
  site/roadmap/tests/routes.test.ts: b332dc5b11a6b5856cbd6d11b083990d5bdb37bd
  site/roadmap/src/shell/shell.tsx: 0b805a22c81bbe1d748ac262ce5e1d7576d46793
  site/roadmap/src/data/loadSite.ts: 5e0170c37d1b2273c6693c9797e9dbdcfd823b5f
  site/roadmap/src/ui/DownloadAction.tsx: 1b882d21e538f7cdb533f0502c97f01a71ed77a1
  site/roadmap/src/data/wording.ts: ec0a558f85b854e452da518768e4cc948732e32f
  site/roadmap/src/data/features.ts: 41dceb7b6beb148f6c227696b01572c4f6108728
  site/roadmap/src/ui/Progress.tsx: 384cd579e9614e08947d9aa22807da1b19e03e71
  site/roadmap/src/ui/ReleaseStory.tsx: 71affc746896ba5740a903e291c974e726eff18c
  site/roadmap/src/ui/Donut.tsx: 1363041fcd0ffdd22a09da79bec43a5c6aa7d1e2
  site/roadmap/src/data/boardChart.ts: ec4ae4cc3aed11a40c7d282333a626676fb45fd4
  site/roadmap/tests/boardChart.test.ts: b052c099a7f16304035a1a41e20054301a176d9b
  .github/workflows/ci.yml: dfd5fd2e33384e454d1b602238bfcc48b2bbd4f1
  site/roadmap/src/data/stops.ts: 7a0723b5cb73cc8a0b1f45b911197ce614df0db6
  site/roadmap/src/scene/FinishArch.tsx: edea77be3a5e183e67a4146bdb74e42f7d3ab2b0
  site/roadmap/src/state/controls.ts: f1aea42e9444775d66100b9ac560837f17c12b70
  site/roadmap/src/scene/billboard.ts: 070ef6c2e244f71a2e9f966f70b6579093bc15ef
  site/roadmap/src/scene/occlusion.ts: d95d6efbafed19794f50c3f7f7db039dcf924b71
  site/roadmap/tests/framing.test.ts: 7bb1b6ea00acbc8179fbca897596859807ddbec1
  site/roadmap/src/ui/RoadFallback.tsx: 32429435c48871c556b1899f1b027d8c1731c003
---
# Roadmap site

The Pages site is one React app (`site/roadmap/`) with six entries that share one shell: Home (`/`), Board (`/board/`), Feature map (`/features/`), Screens (`/screens/`) the Roadmap road (`/roadmap/`) and Help (`/help/`). Help bundles the app's own Markdown articles at build time, so one source feeds both (repo: site/roadmap/src/pages/help.tsx#L4-L18). Vite builds them into `docs/` next to hand-written files, so a build removes and rewrites only the paths listed in `generated.ts` (repo: site/roadmap/generated.ts#L6-L17; repo: site/roadmap/vite.config.ts#L51-L56). The issue list behind this shape, with evidence per ID, is `docs/audit/site-consumer-audit-2026-12.md`.

## Addresses and links

Pages publishes `docs/` under `/TrueBalance/`, so a root-absolute link breaks. Each HTML entry declares its relative root in `data-root`, and `siteUrl()` resolves every link from it (repo: site/roadmap/src/shell/site.ts#L11-L13; repo: site/roadmap/src/data/root.ts#L8-L15). The old `docs/roadmap/*.html` addresses are redirect pages, and `404.html` links the six pages. `tests/routes.test.ts` checks the entries and `tests/pagesPaths.test.ts` fails on a root-absolute link (repo: site/roadmap/tests/routes.test.ts#L12-L42).

## Shell

`shell.tsx` renders the header, the small-screen menu and the footer (repo: site/roadmap/src/shell/shell.tsx#L54-L113). The Product/Tech switch appears only where a page sets `views`: Board, Feature map and Roadmap. Home and Screens ignore a stored Tech setting. The footer carries the disclaimer, the data date, and a saved-copy line when GitHub could not be reached (repo: site/roadmap/src/shell/shell.tsx#L117-L134). The approved drawings in `docs/demo/` wear the same header through `docs/shared/header.js` and `docs/shared/site.css`.

## Data

Pages never call GitHub directly. `loadSite.ts` reads the board file, the releases and the pull requests without a token, caches them, and falls back to the stale entry and then to the copies bundled at build time (repo: site/roadmap/src/data/loadSite.ts#L115-L156; repo: site/roadmap/src/data/loadSite.ts#L296-L325).

**Published is what GitHub says.** `publicationOf` returns published, none or unknown; a draft is not visible to the page and counts as none (repo: site/roadmap/src/data/loadSite.ts#L226-L237). `DownloadAction` turns that into "Download for Windows", "Download opens soon" or "Open the releases page" (repo: site/roadmap/src/ui/DownloadAction.tsx#L13-L52). `releaseLine` says a version is released only when GitHub lists it (repo: site/roadmap/src/data/wording.ts#L23-L27).

`features.ts` rolls board rows up into visitor-facing features: working, and what is still improving (repo: site/roadmap/src/data/features.ts#L22-L49). `upcoming` lists only unfinished groups (repo: site/roadmap/src/data/wording.ts#L47-L66). Editable copy is in `content/mission.json`, `home.json` and `screens.json`; every trust row in `mission.json` names its line in `docs/trust.md`.

## The board's numbers

`boardChart.ts` counts the rows, and `overall` is the one progress number every page shows (repo: site/roadmap/src/data/boardChart.ts#L40-L43). The test compares the counts with `.agent/scripts/roadmap_counts.py` (repo: site/roadmap/tests/boardChart.test.ts#L1-L20). Checking a row off on main moves the site with no rebuild. The build is committed, and CI rebuilds it and fails on drift (repo: .github/workflows/ci.yml#L79-L88).

## The road

Stops run in order: mission and audience, values, what works today, versions, what is next, vision, destination (repo: site/roadmap/src/data/stops.ts#L108-L181). The destination reads `targetDate`; when it is empty the banner says "Date to be set" (repo: site/roadmap/src/data/stops.ts#L82-L105). Celebration runs only when the owner sets `destinationReached` (repo: site/roadmap/src/scene/FinishArch.tsx#L19-L21).

**Controls.** The wheel and the page keys belong to the page. Keys walk only while the stage has focus (repo: site/roadmap/src/state/controls.ts#L8-L35).

**Framing.** `sizes.ts` holds the sign sizes. While a stop is read, `cameraPose` aims at the sign's centre and `readDistance` pulls back until the whole sign fits the frame's shape (repo: site/roadmap/src/scene/camera.ts#L49-L56; repo: site/roadmap/src/scene/camera.ts#L59-L96). Signs turn and tilt to the camera (repo: site/roadmap/src/scene/billboard.ts#L15-L19), and other signs in the way are hidden (repo: site/roadmap/src/scene/occlusion.ts#L41-L47). `tests/framing.test.ts` checks every stop at four aspects (repo: site/roadmap/tests/framing.test.ts#L32-L44). The walker can be outside the frame while a sign is read.

Reduced motion or no WebGL gets the same stops as a plain list, with a way back to 3D when 3D is possible (repo: site/roadmap/src/ui/RoadFallback.tsx#L11-L35).

## Build and run

```bash
cd site/roadmap
npm ci
npm run dev
npm test
npm run build   # rewrites the generated paths in ../../docs/
```

## Progress cards on the Board

- One counting rule feeds the cards and the Roadmap: whole board is `overall`, launch scope is `delivery` (Plan: Later left out), and open rows stack by kind and severity (repo: site/roadmap/src/data/boardChart.ts#L99-L127).
- The Tech view draws two life meters, a stacked histogram and a screen-reader table (repo: site/roadmap/src/ui/Progress.tsx#L19-L96). The Product view leads with one release meter, then the destination and open work grouped Ship, Polish, After launch (repo: site/roadmap/src/ui/ReleaseStory.tsx#L1-L51).
- Beside that meter, `Donut.tsx` draws overall status from `donutSlices` (Done plus `openGroups`, no second parse), with 80% and 90% milestone ticks and the mission date (repo: site/roadmap/src/ui/Donut.tsx#L20-L70).
- When GitHub cannot be read, the copy shipped with the site is dated from its `Last-Modified` header, with no extra request (repo: site/roadmap/src/data/loadSite.ts#L309-L323).
