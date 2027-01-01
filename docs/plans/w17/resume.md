# W17 resume (fifth run, paused by owner on Dec 31)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239. CI was 7/7 green on 694e3e7a.

Done
- TD-329 and BG-390 built. BG-390 reviewed once: backend search found no UTC "today" or default-year bypass beyond log-file dating; frontend checked by grep, clean.

In the worktree, NOT committed, NOT built or tested (do not discard)
- TD-183 import gaps, worker stopped partway: backend partly written (13 modified files plus `tests/TrueBalance.Tests/Imports/ColumnMatchImportTests.cs`); `SortScreen.test.tsx` has new tests but the frontend (API types, table picker, column list, layout gate for Word and HTML) is not written.

Left, in order
1. Finish decisions 1 to 3 from `pack-import.md`, build, run the tests, then commit. TD-183 is ticked but its gaps are open: set status Done only when all three pass.
2. TD-181, TD-182 (test that synthetic SSN, EIN and address are in nothing stored, the kept file included).
3. BG-377, 379, 380, then 376, 378. Notes: S corporations use fee account 6200; sole proprietors have no 2100 and no 1100 Accounts Receivable in the seed chart, so build one add-on-first-use helper in BG-380 and reuse it; BG-378 must not leave income overstated on a bounced cash sale.
4. Confirm UTC-failing tests exist for ReminderIcs, receipts index and PurgeOriginals year; flaky MoneyPathTests 20 runs; test:layout; council; black-box QA; CHANGELOG; docs/ rebuild; wiki_lint; advisor.
5. TD-098 table: open Dependabot PRs (read head SHAs fresh). TD-096 waits on PR 215.

Notes
- `npx tsc -b` locally errors in src/shared/assets.ts and vite.config.ts (older than this work).
- gstack-checks reports UNMAPPED; run dotnet test and vitest directly.
- The mockup's committed copy matches the approved hash; the working copy differs by line endings only.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md, and continue with a new cap."
