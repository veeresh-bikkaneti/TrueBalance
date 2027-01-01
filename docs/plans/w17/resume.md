# W17 resume (fourth run, stopped near the 80% token line)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239, head cc1cf1dc plus this note. CI not yet read for cc1cf1dc.

Done
- TD-329, BG-390 (including local timestamps on Sort, Templates, register, "Posted at"; backend 1447 passed, 3 skipped; frontend 390 passed).

Left, in order
1. `gh pr checks 239`; fix red first.
2. W17b decisions 1 to 3 (TD-183 import gaps; set its status to Done only when all three pass).
3. TD-181, TD-182.
4. BG-377, 379, 380 (380 adds 2100 on first use), then 376, 378.
5. Reviewer pass over all BG-390 commits (never reviewed independently), flaky MoneyPathTests 20 runs, test:layout, council, QA, CHANGELOG, docs/, advisor.
6. TD-098 table: open Dependabot PRs 177-181, 228-234, 237 (read head SHAs fresh). Moderate alert 116: minimatch, dev dependency, fixed in 11.0.25; PR 237 bumps to 11.0.31, only its wiki check fails.
TD-096 waits on PR 215 (open).

Notes
- `npx tsc -b` locally errors in src/shared/assets.ts and vite.config.ts (not from these changes).
- gstack-checks reports UNMAPPED on this repo; run dotnet test and vitest directly.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md, and continue with a new cap."
