# W17 resume (seventh run, 2027-01-01, stopped at the token cap)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239. Main was merged into the branch with `gh pr update-branch`.

Done
- TD-329 and BG-390 built (TD-329 not QA-run). TD-183 built, not reviewed or QA-run.
- Designs written: `TD-181.md` (tax forms keep a masked copy only), `flows.md` (shared shape for BG-376 to 380). Gates: `GATES.md`.

In progress, UNCOMMITTED in the worktree (do not discard)
- TD-181/182: `IPaperKind.cs`, `PaperUseCases.cs`, `KindsModule.cs`, new `Kinds/Tax/TaxFormKinds.cs`, new `Tests/Papers/TaxFormPaperTests.cs`.
- 18 pass, 2 fail (names not captured; rerun the TaxFormPaperTests filter).
- Still to check: UI check screen for the two kinds; W-9 name line is kept readable (under 4 digits); upload and inbox-watch routes still save originals; wiki page and backlog rows.

Left, in order
1. Fix the 2 tests, run /verify, commit TD-181/182.
2. BG-380 (builds `MoneyEventPosting` and `AccountOnFirstUse`), 377, 379, 378, 376, as in `flows.md`.
3. UTC-failing tests for ReminderIcs, receipts index, PurgeOriginals year; MoneyPathTests flaky test 20 runs.
4. Full suite, test:layout, council (include TD-183), black-box QA (TD-329 too), CHANGELOG, docs/ rebuild, wiki_lint, advisor.
5. TD-096 waits on PR 215. TD-098: print the Dependabot command list (#178 is already merged).

Cost note: cached reads were about 93% of the spend. A cheap worker with a 40-call limit used most of it on one pair of rows. Either raise the cap (about 8M per two or three rows) or count cached reads separately, as AGENTS.md section 3 does.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md, and continue with a new cap."

