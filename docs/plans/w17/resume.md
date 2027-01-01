# W17 resume (fourteenth run, 2027-01-01, stopped near the token stop line, 8M cap)

Done this run
- BG-379 screen (`features/card-payout/`), split rows hidden, S-corp 6200 test. Row not ticked.
- BG-380 backend: `/api/guided/loan-payments`, `card-payments`, `card-interest` (overview, /preview, save). 48 GuidedMoney and LockGuardWalk tests pass.
- Wiki hashes refreshed (the `wiki` CI check was red). Page text was not updated for the new modules.

Left, in order
1. BG-380 screens (mockup `#loan`) for the three routes, plus the card label change in the mockup marked "changed after approval". Read the request shapes from the `*UseCases.cs` records.
2. BG-379 leftovers: test:layout, check a reversed split row can be split again, wiki page.
3. BG-378, then BG-376.
4. TD-329 QA, TD-181/182 ticks, vitest for papers reload after a refusal, clock tests (W17b decision 4), decisions 1-3 if not built.
5. Full suite, test:layout, CI, council, black-box QA, ticks, CHANGELOG, docs/ rebuild, wiki pages, advisor final review, mark ready.

Notes
- `/verify` (gstack-checks) ends UNMAPPED: the repo has no `.gstack/pregate.json`. 591 selected tests passed.
- Loan interest posts to 6350 (sole proprietor) or 5700 (S corporation).
- Card interest duplicate check: posted entry on the statement date crediting the card and debiting an expense account named "interest". Amount not compared.
- Screen differences from mockup (card payout): "Post new entry" adds date and account fields; fee account is read-only; bank line picker has no 3-day filter.
- `OfflineCPA/.claude-tmp` has no tracked files now; the old owner step is done.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
