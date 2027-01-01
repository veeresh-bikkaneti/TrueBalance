# W17 resume (nineteenth run, 2027-01-01, stopped near 80% of the 8M cap)

Done this run
- Fixed the CI lint warning on the customer money screen (a328b915).
- BG-376 design written (BG-376.md). Payroll tax payment note in votes.md corrected (never 2260).
- BG-376 backend started, NOT on this branch: `wip/w17-bg376-backend` (bbb4e185). Build clean; 9 of 21 payroll tests fail (8 new route tests and LockGuardWalk): test host crashes (TaskCanceledException, BackgroundService StopHost), root error not found.

Left, in order
1. CI frontend red: `card-payout 390@1.5: clipped Split a card payout` (layout-check.mjs). Fix, then tick BG-379 and BG-380.
2. BG-376: on the wip branch find the crash (get the first exception from one route test), add the legacy-row upgrade test, review the diff, cherry-pick, then the screen (no payroll screen exists yet; include "Record a payroll run").
3. BG-378: council, QA, tick.
4. Vitest for papers reload after a refusal; confirm clock tests and decisions 1-3 tests; MoneyPathTests 20 runs.
5. Wiki text for guided money modules, council, black-box QA, ticks, CHANGELOG, docs/ rebuild, advisor final review, mark ready. TD-096 waits on PR 215 (still open).

For council
- Bounce candidates include opening-balance lines; a bounce now blocks reversing that entry (may block re-saving opening balances).
- Customer money screen differs from mockup: added date, bank account, fee account and income account fields; deposit "Held in" is a note (always 2500); Status and "What now?" selects added; fee account default picked by name.

Notes
- TD-329 backlog row has status and role columns swapped.
- One BG-376 builder used about 4.9M tokens. Give the next one a much smaller slice.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
