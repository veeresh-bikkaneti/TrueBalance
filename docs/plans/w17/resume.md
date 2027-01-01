# W17 resume (third run, W17b prompt, stopped: token cap exceeded)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`. Draft PR 239. Cap was 8M and 70 turns;
the run ended near 16.8M, almost all cached reads by one builder (15.7M in 135 tool calls).
Next time: brief one row at a time and cap the builder's tool calls.

Done in this run
- TD-329 run end to end with a temp data folder, real AppData hashes unchanged, ticked.
- BG-390 code and tests (local date for every "today" and default year, tax payments loads once).
  Backend 1442 passed, 3 skipped; frontend 385 passed. NOT reviewed, no backlog row yet.
  Receipts index and upload year have no new test. `BuildReport.cs` near line 1098 still filters
  audit rows by UTC date.

BG-390 is done and ticked (Dec 31). Left as nits, no row yet: SortScreen.tsx and TemplatesScreen.tsx
show UTC timestamps with appDate; BuildReport.cs "Posted at" prints unlabelled UTC; the register's
postedAtUtc may lack a "Z" (not checked).

Left, in order
1. W17b decisions 1 to 3 (TD-183 import gaps).
2. TD-181, TD-182.
3. BG-377, 379, 380 (BG-380 adds 2100 on first use; reuse it for 2500), then BG-376, 378.
4. Flaky MoneyPathTests 20 runs, test:layout, council, QA, TD-098 Dependabot table, CHANGELOG, docs/, advisor.
TD-096 waits on PR 215 (still open).

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md, and continue with a new cap."
