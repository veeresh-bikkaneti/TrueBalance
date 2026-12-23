# TrueBalance docs

| Folder | What's in it |
|---|---|
| `index.html`, `board/`, `features/`, `screens/`, `roadmap/` | The Pages site: Home, Board, Feature map, Screens, Roadmap. Built from `site/roadmap` (`npm run build`); the build rewrites only the paths listed in `site/roadmap/generated.ts`. The board reads `backlog/backlog.md` live |
| `backlog/backlog.md` | The one backlog: epics, shipped features, bugs, tech debt. Check an item off here and the board follows |
| `demo/` | Approved screen mockups for each release, linked from the site |
| `research/review.md` | Full review of commit 406eec1: tests run, security, accounting correctness, competitor gaps, IRS recordkeeping fit, PII design, target architecture, ranked plan, migration path |
| `research/verified-facts.md` | Every external fact the plan relies on, with sources and confidence votes |
| `research/r1-competitor-research.md` | Competitor research (R1): comparison matrix, ranked ideas to adopt, changes to plan, feeds into prompts 03-15 |
| `research/r1-evidence.md` | Evidence pack for R1: raw findings with sources for all 11 topics across all studied tools |
| `archive/prototype/` | November prototype notes (research, task list, old roadmap). Not the shipping app |
| `archive/prototype/roadmap/build-map.html` | Old visual dashboard of the 17 build prompts. Open in a browser |
| `archive/prototype/roadmap/roadmap.md` | Old text roadmap: phases, lanes, "done when", decision points |
| `archive/prototype/roadmap/feature-board.md` | Superseded Dec 4 2026 by `backlog/backlog.md` (kept in the archive) |
| `architecture/consistency-review.md` | Layer review against the ADRs, arena results, scale notes |
| `specs/prompts/` | One self-contained agent spec per PR (`INDEX.md` lists order, branches, caps, dependencies) |
| `adr/` | Architecture decision records (0001 to 0011) |
| `backlog/product-backlog.md` | Superseded Dec 4 2026 by `backlog/backlog.md`; its Definitions of Ready and Done still apply |
| `mockups/setup-wizard.html` | Approved clickable setup-wizard mockup. Open in a browser |

New here? Read `/AGENTS.md` first.
