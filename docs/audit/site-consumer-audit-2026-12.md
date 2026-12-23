# Site audit: a page people can choose, trust and download from (Dec 2026)

Branch `feat/site-consumer-home`, from main `3b1966d`. Sizes are CSS pixels. "Browser" means the built `docs/` folder served under `/TrueBalance/` and driven in Chromium. Tests are in `site/roadmap/tests/`.

## Result by issue

| ID | Problem | Result | Evidence |
|---|---|---|---|
| S1 | No way to download | Fixed | Home shows one of three states read from GitHub releases. Browser: published fixture gives "Download for Windows" to that release page, no release gives "Download opens soon" and "See the screens", failure gives "Open the releases page". `home.test.tsx` |
| S2 | "Released" shown for drafts | Fixed | Both 1.0 releases are drafts [Tested]. The site says "Built, not yet published" until GitHub lists the version. "Released" is absent from Home in all three browser runs. `wording.ts` |
| S3 | "Open source" with no license | Fixed on the site | Copy says "free, with its source on GitHub". The README wording stays on row TD-077, which needs the owner's license pick |
| S4 | Drawn pictures instead of the app | Fixed | Home and Screens use captures of the running app with example data |
| S5 | Home does not explain the product | Fixed | At 390 by 844 the headline, the description and the main button end at 359 px |
| S6 | Privacy claims disagree | Fixed | One trust table; each row in `mission.json` names its line in `docs/trust.md` |
| S7 | Road signs cut off | Fixed | `framing.test.ts` checks all four corners at every stop at four aspects. Browser: seven stops viewed at 1440 and 390 |
| S8 | Road takes the wheel and the keys | Fixed | Browser: Page Down with focus in the nav scrolls 204 px and the walker stays at stop 1; a wheel turn over the road scrolls 200 px and the walker stays. `controls.test.ts` |
| S9 | Addresses | Fixed | `/`, `/roadmap/`, `/board/`, `/features/`, `/screens/`; four old addresses redirect. Browser: all four land, no internal 404 |
| S10 | "Almost" under Works today | Fixed | A feature works when its built part works; what is left is listed as "still improving". `features.test.ts` |
| S11 | "Delivered" and confetti before the goal | Fixed | Banner reads "Ready for small businesses", "Date to be set". Celebration waits for `destinationReached`. `finishArch.test.ts` |
| S12 | Internal notes in Product view | Fixed | `pages.test.tsx` and `infoPanel.test.tsx` reject ticket, wave, seat and branch names |
| S13 | Finished work listed as next | Fixed | `upcoming()` drops finished groups |
| S14 | Two progress numbers | Fixed | One `overall()` count feeds every page |
| S15 | Tech setting follows to Home | Fixed | The switch applies only on Board, Feature map and Roadmap. `shell.test.tsx` |
| S16 | Screens written for developers, no h1 | Fixed | One h1 per page in the browser run. `screens.test.tsx` |
| S17 | Stripes everywhere | Fixed | Stripes only behind the Home masthead; plain everywhere else, seen in the screenshots |
| S18 | Phone header 193 px | Fixed | 61 to 63 px at 390 |
| S19 | Tech board 41,000 px tall | Fixed | The columns scroll inside a labelled region, Done shows 10 cards until "Show all". `pages.test.tsx` |
| S20 | Plain list has dead buttons and no way back | Fixed | "Back to the 3D road" button; `fallback.test.tsx` |
| S21 | Strip loses its place | Fixed | Current stop is marked and scrolled into view. `mapStrip.test.tsx`; browser: last stop in view at 1440, 1117, 390 |
| S22 | Titles, favicon, share picture | Fixed | `routes.test.ts` |
| S23 | Header misaligned | Fixed | Header, main and footer share one column |
| S24 | Repeated feature cards | Fixed | Drawn thumbnails removed, each feature appears once per page |
| S25 | Blank signs, "Big milestone" | Fixed | Every sign has a line; releases use plain names |
| S26 | Demo pages in blue, a covered button | Fixed | Site tokens in `docs/shared/site.css`; `check-screen.mjs` passes |
| S27 | Footer | Fixed | Disclaimer, links, data date and saved-copy note. `shell.test.tsx` |
| S28 | Small tap targets | Fixed | Browser: no link, button or field under 44 px tall on five pages, both views, 390 and 1440 |

## Decisions

- Fact: Pages serves under `/TrueBalance/` and pages now sit at two depths. Implication: a root-absolute link breaks. Decision: each page declares its relative root and one `siteUrl()` helper resolves links. Council vote 3 of 3.
- Fact: the sign's size and the frame's shape are known. Implication: the distance that fits a whole sign can be computed. Decision: aim at the sign's centre and pull back from the aspect; the field of view stays 42. Council vote 3 of 3.
- Fact: turning a sign on its upright axis alone left its top edge wider than its bottom. Decision: the sign also tilts to the camera, and the camera sits on the far side of the road so the road shows beside the sign.
- Fact: the walker stands a sign's width away. Implication: a whole sign and the walker do not always fit together. Decision: while a sign is being read the sign wins, and the walker can be outside the frame.

## Why row 12 of the layout audit is reopened

`site-layout-audit-2026-12.md` closed row 12 because the wheel was meant to be the walk control. The owner's brief reverses that: a visitor who scrolls or presses Page Down expects the page to move. The wheel no longer walks, and keys walk only while the road itself has focus. The strip and the previous and next buttons still walk.

## Left for the owner

- Publish the 1.0.1 release. The site picks it up with no edit.
- Pick a license (TD-077).
- Set `targetDate` in `mission.json`.

Some captures on Home show screens newer than the 1.0.1 draft, and the caption says so. Row TD-090 tracks retaking them.
