# W17 resume (twentieth run, 2027-01-01, stopped near 5.6M of the 8M cap)

Done this run
- Card payout clip at 390@1.5 fixed and pushed (60243310): guided grids use min(…, 100%) tracks. Local check of card-payout, loan-payment and customer-money passes at every width and zoom; 29 screen tests pass. CI result for 60243310 not read yet.
- BG-376: the test host crash did not reproduce. On `wip/w17-bg376-backend` (worktree `.worktrees/w17/.worktrees/bg376`) all 8 PayrollYearRouteTests fail; the one read in detail, A_reversed_payment..., gets HTTP 500 from POST /api/payroll/taxes. Server log lines are masked, so get the exception in a debugger or a temporary catch in the test host. LockGuardWalk not rerun.

Left, in order
1. Read CI on PR 239 (`gh pr checks 239`). If frontend is green, check Done-when and tick BG-379 and BG-380.
2. BG-376: find the 500, fix, rerun payroll tests and LockGuardWalk, check votes.md (payroll tax payment never uses 2260), add the legacy-row upgrade test, cherry-pick -n, then the screen (include "Record a payroll run").
3. BG-378: council, QA, tick.
4. Vitest for papers reload after a refusal; confirm clock tests and decisions 1-3 tests; MoneyPathTests 20 runs.
5. Wiki, council, black-box QA, ticks (TD-329 row has status and role swapped), CHANGELOG, docs/ rebuild, advisor final review, mark ready. TD-096 waits on PR 215 (open).

Local layout check
- `bash .scratch/w17/layout.sh` (full; runs past 10 minutes here) or `layout-guided.sh` (builds screens first; needs the filtered script copy it was made for). The screens must be built first (`npm run build`), or stale screens fail.

For council
- Bounce candidates include opening-balance lines; a bounce blocks reversing that entry.
- Customer money screen differs from mockup: added date, bank, fee and income account fields; deposit "Held in" is a note (always 2500); Status and "What now?" selects added; fee account default picked by name.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."

QA safety
- Always set TRUEBALANCE_DATA_FOLDER to a temp folder when running Backend.dll. With only --contentRoot, vault setup answered "already has a passphrase" on a fresh folder, so the vault may be read from the real data folder [Inferred, not confirmed in code]. Real db and vault were not modified (dated Dec 23).
