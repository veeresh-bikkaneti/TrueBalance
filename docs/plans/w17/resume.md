# W17 resume (sixth run, Jan 1, stopped at the token cap)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239.

Done
- TD-329 and BG-390 built (TD-329 not QA-run).
- TD-183's three import gaps built; full dotnet test and vitest passed before commit. Not reviewed, not QA-run, test:layout not run.

Left, in order
1. Wiki: `wiki_lint.py` had 10 STALE entries. Add the TD-183 note to `wiki/entities/statement-import.md`, check the claims, then `--refresh`. Set TD-183 status Done with evidence.
2. TD-181, TD-182 (test that synthetic SSN, EIN and address are in nothing stored, the kept file included).
3. BG-377, 379, 380, then 376, 378. S corporations use fee account 6200; sole proprietors have no 2100 or 1100 in the seed chart, so build one add-on-first-use helper in BG-380 and reuse it; BG-378 must not leave income overstated on a bounced cash sale.
4. TD-329 QA, UTC-failing tests for ReminderIcs, receipts index and PurgeOriginals year; flaky MoneyPathTests 20 runs; test:layout; council; black-box QA; CHANGELOG; docs/ rebuild; wiki_lint; advisor.
5. TD-098: owner's Dependabot step. TD-096 waits on PR 215.

Notes
- A cheap-tier worker used about 4.75M tokens (mostly cached reads) on finishing TD-183. Give each worker a small brief and a tool-call limit, or raise the cap.
- `npx tsc -b` errors in src/shared/assets.ts and vite.config.ts predate this work.
- gstack-checks reports UNMAPPED; run dotnet test and vitest directly.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md, and continue with a new cap."
