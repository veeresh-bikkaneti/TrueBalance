# W17 resume (stopped Dec 31: token cap passed, about 12.6M+ of 11M)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17` (not the `..\TrueBalance-wt` path: the folder guard). Draft PR 239 replaces 238 (trailers).

Done
- Mockups committed; votes in `votes.md`.
- Lane E: board corrections, six Later rows (TD-334 to TD-339), TD-098 unticked. Windows 297 of 308.
- Lane C: platform status section. Worker reports 244 roadmap tests, tsc and wiki_lint pass.
- Lane A, TD-329 only: built. Worker reports 121 tests and wiki_lint pass. Not run end to end.

Left, in order
1. TD-329: run Backend.dll with a temp data folder, hash real AppData before and after, then tick.
2. Lane A: TD-183, TD-181, TD-182.
3. Lane B: BG-377, 379, 380, then 376, 378 (copy of mockup already in docs/mockups; see votes.md: 2100 is not in the sole-proprietor chart).
4. TD-098: owner merges or closes Dependabot PRs.
5. Full suite, test:layout, council, QA, docs/ rebuild, CHANGELOG, CI, advisor final review. None of these has run.
TD-096 waits on PR 215.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and continue W17 with a new cap."
Untracked leftovers: `.worktrees/w17-a/docs/plans/w17/lint-*.txt`.
