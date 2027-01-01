# W17 resume (eighth run, 2027-01-01, stopped at 80% of the 8M cap)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239. Nothing uncommitted.

Done this run
- TD-181/182 committed and ticked. Fixed a regression it caused: SetPaperKind built the model before setting the kind, so saved receipt layouts stopped matching.
- Full suite 1463 passed, 1 failed (a vault test setup), then all 13 vault tests passed after the fix. The full suite was not rerun after that last test-only edit. Vitest 393 of 393.

Open on TD-181
- A scanned or unreadable W-2/W-9 PDF still keeps its sealed original (TD-181.md "Limits"). Owner may want this stricter.
- TD-181/182 not QA-run or council-reviewed.

Left, in order
1. BG-380 (builds `MoneyEventPosting` and `AccountOnFirstUse`), 377, 379, 378, 376, as in `flows.md`.
2. TD-329 QA run; UTC-failing tests for ReminderIcs, receipts index, PurgeOriginals year; MoneyPathTests 20 runs.
3. Full suite, test:layout, council (TD-183 and TD-181), black-box QA, CHANGELOG, docs/ rebuild, wiki_lint, advisor.
4. TD-096 waits on PR 215 (open). TD-098: PRs 237, 240, 241 all fail backend, frontend and windows checks.

Cost note: one pair of rows cost about 6.4M with cached reads. The five flows will not fit in one 8M cap.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md, and continue with a new cap."
