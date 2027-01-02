---
checked:
  site/roadmap/tests/routes.test.ts: a2949d9dfd4ab515aa2559e9d3375ff7ec897f09
  site/roadmap/src/shell/shell.tsx: 05534bda2494667a8638797df22e9477e7fdd2ee
  site/roadmap/src/data/loadSite.ts: b28ce889d5c17dcfeacec21ef26b6679cf3ff135
  site/roadmap/src/ui/DownloadAction.tsx: 1b882d21e538f7cdb533f0502c97f01a71ed77a1
  site/roadmap/src/data/wording.ts: ec0a558f85b854e452da518768e4cc948732e32f
  site/roadmap/src/data/features.ts: 41dceb7b6beb148f6c227696b01572c4f6108728
  site/roadmap/src/data/boardChart.ts: ec4ae4cc3aed11a40c7d282333a626676fb45fd4
  site/roadmap/tests/boardChart.test.ts: b052c099a7f16304035a1a41e20054301a176d9b
  .github/workflows/ci.yml: 330c5fb04e2a06cc9e1f11e8376ac679b0ba1d81
  site/roadmap/src/data/boardStages.ts: fd4613116678f92df27072ed67bb806db0729d26
  site/roadmap/src/data/platformStatus.ts: ce36a288ebf6b207531949ffb8a5f7bec70cb8ad
  site/roadmap/src/pages/board.tsx: bb6399352304fca7d5fe0cc66f679c91055fbc69
  site/roadmap/src/data/stops.ts: 7a0723b5cb73cc8a0b1f45b911197ce614df0db6
  site/roadmap/src/scene/FinishArch.tsx: edea77be3a5e183e67a4146bdb74e42f7d3ab2b0
  site/roadmap/src/state/controls.ts: f1aea42e9444775d66100b9ac560837f17c12b70
  site/roadmap/src/scene/billboard.ts: 070ef6c2e244f71a2e9f966f70b6579093bc15ef
  site/roadmap/src/scene/occlusion.ts: d95d6efbafed19794f50c3f7f7db039dcf924b71
  site/roadmap/tests/framing.test.ts: 7bb1b6ea00acbc8179fbca897596859807ddbec1
  site/roadmap/src/ui/RoadFallback.tsx: 32429435c48871c556b1899f1b027d8c1731c003
  site/roadmap/src/ui/Progress.tsx: 384cd579e9614e08947d9aa22807da1b19e03e71
  site/roadmap/src/ui/ReleaseStory.tsx: 71affc746896ba5740a903e291c974e726eff18c
  site/roadmap/src/ui/Donut.tsx: 3c7d54bd6f21ec6eeb20c951c2489f08d7802be2
---
# Roadmap site

The Pages site is one React app (`site/roadmap/`) with five entries that share one shell: Home (`/`), Board (`/board/`), Feature map (`/features/`), Screens (`/screens/`) and the Roadmap road (`/roadmap/`). Vite builds them into `docs/` next to hand-written files, so a build removes and rewrites only the paths listed in `generated.ts` (repo: site/roadmap/generated.ts#L6-L17; repo: site/roadmap/vite.config.ts#L51-L56). The issue list behind this shape, with evidence per ID, is `docs/audit/site-consumer-audit-2026-12.md`.

## Addresses and links

Pages publishes `docs/` under `/TrueBalance/`, so a root-absolute link breaks. Each HTML entry declares its relative root in `data-root`, and `siteUrl()` resolves every link from it (repo: site/roadmap/src/shell/site.ts#L11-L13; repo: site/roadmap/src/data/root.ts#L8-L15). The old `docs/roadmap/*.html` addresses are redirect pages, and `404.html` links the five pages. `tests/routes.test.ts` checks the entries and `tests/pagesPaths.test.ts` fails on a root-absolute link (repo: site/roadmap/tests/routes.test.ts#L12-L41).

## Shell

`shell.tsx` renders the header, the small-screen menu and the footer (repo: site/roadmap/src/shell/shell.tsx#L54-L113). The Product/Tech switch appears only where a page sets `views`: Board, Feature map and Roadmap. Home and Screens ignore a stored Tech setting. The footer carries the disclaimer, the data date, and a saved-copy line when GitHub could not be reached (repo: site/roadmap/src/shell/shell.tsx#L117-L192). The approved drawings in `docs/demo/` wear the same header through `docs/shared/header.js` and `docs/shared/site.css`.

## Data

Pages never call GitHub directly. `loadSite.ts` reads the board file, the releases and the pull requests without a token, caches them, and falls back to the stale entry and then to the copies bundled at build time (repo: site/roadmap/src/data/loadSite.ts#L115-L156; repo: site/roadmap/src/data/loadSite.ts#L296-L325).

**Published is what GitHub says.** `publicationOf` returns published, none or unknown; a draft is not visible to the page and counts as none (repo: site/roadmap/src/data/loadSite.ts#L249-L260). `DownloadAction` turns that into "Download for Windows", "Download opens soon" or "Open the releases page" (repo: site/roadmap/src/ui/DownloadAction.tsx#L13-L52). `releaseLine` says a version is released only when GitHub lists it (repo: site/roadmap/src/data/wording.ts#L23-L27).

`features.ts` rolls board rows up into visitor-facing features: working, and what is still improving (repo: site/roadmap/src/data/features.ts#L22-L49). `upcoming` lists only unfinished groups (repo: site/roadmap/src/data/wording.ts#L47-L66). Editable copy is in `content/mission.json`, `home.json` and `screens.json`; every trust row in `mission.json` names its line in `docs/trust.md`.

## The board's numbers

`boardChart.ts` counts the rows, and `overall` is the one progress number every page shows (repo: site/roadmap/src/data/boardChart.ts#L40-L43). The test compares the counts with `.agent/scripts/roadmap_counts.py` (repo: site/roadmap/tests/boardChart.test.ts#L1-L20). Checking a row off on main moves the site with no rebuild. The build is committed, and CI rebuilds it and fails on drift (repo: .github/workflows/ci.yml#L79-L88).

## Board stages

The Tech board puts each ticket in one of five stages: New, In progress, PR, QA and Delivered. `boardStages.ts` works them out on the page from main's backlog row and the pull request list, with no fetch of its own (repo: site/roadmap/src/data/boardStages.ts#L4-L8). A pull names a ticket from its title, body or head branch, but only a title or branch mention can deliver it, and a part mark on that mention blocks delivery (repo: site/roadmap/src/data/boardStages.ts#L55-L61). `stageOf` checks Delivered first, then QA, PR and In progress. A Delivered row with no merged pull naming it links the newest PR its backlog evidence names (repo: site/roadmap/src/data/boardStages.ts#L71-L84).

`board.tsx` passes the pull list to `stageRows` only when it is live, meaning the pull source exists and is not a stale copy (repo: site/roadmap/src/pages/board.tsx#L38-L42). Otherwise `stageRows` maps the backlog's own status to a stage and links no PR, except that a Delivered row links the newest PR in its backlog evidence, and the page says "Live stages unavailable, showing main" (repo: site/roadmap/src/data/boardStages.ts#L90-L101; repo: site/roadmap/src/pages/board.tsx#L51-L56). The Tech view's PR links are drawn in `Columns` (repo: site/roadmap/src/pages/board.tsx#L294-L331).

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
- Beside that meter, `Donut.tsx` draws overall status from `donutSlices` (Done plus `openGroups`, no second parse), with 80% and 90% milestone ticks and the mission date (repo: site/roadmap/src/ui/Donut.tsx#L21-L71).
- When GitHub cannot be read, the copy shipped with the site is dated from its `Last-Modified` header, with no extra request (repo: site/roadmap/src/data/loadSite.ts#L340-L354).

## Platform status (W17 lane C)
- Each app's count comes from the launch rows: `Plan: Later` rows are left out, a row is done when its box is checked or its status is Done, and an Android row is one whose gap starts "Android:" (repo: site/roadmap/src/data/parseBacklog.ts#L117-L117; repo: site/roadmap/src/data/platformStatus.ts#L19-L29).
- Open rows get plain names from `site/roadmap/src/content/plain-names.json`; a missing name falls back to the gap's first clause (repo: site/roadmap/src/data/platformStatus.ts#L32-L34).
- The Board shows one card per app in both views, with the shared release slot from `mission.targetDate` (repo: site/roadmap/src/ui/PlatformStatus.tsx#L21-L37; repo: site/roadmap/src/pages/board.tsx#L49-L49).
- `.agent/scripts/roadmap_counts.py` prints the Windows and Android counts and rewrites the two Scope baseline lines (repo: .agent/scripts/roadmap_counts.py#L53-L72, #L73-L91). The test `site/roadmap/tests/platformStatus.test.ts` compares the page with the script on the same backlog.md.
