# W17 resume (eighteenth run, 2027-01-01, stopped at 80% of the 8M cap)

Done this run
- Bounced held deposit fixed; a followed-up entry can't be reversed until its follow-up is (a90781ee, 1559 backend tests pass).
- Customer money screen, all four flows plus won and mark-as-earned (f9dd7dd4, 756ace67); shared entry helpers moved to shared/guided (cee7a4b0). 435 frontend tests, tsc, lint and wiki_lint pass locally.
- layout-check now zooms card-payout, loan-payment and customer-money. The script has no dark-mode pass.

Left, in order
1. `gh pr checks 239` on cee7a4b0 (not seen yet; CI runs the layout check). Green: tick BG-379 and BG-380.
2. BG-376 (payroll year-end totals and paying payroll taxes). BG-378 is ticked after council and QA.
3. Vitest for papers reload after a refusal; confirm clock tests and decisions 1-3 tests; MoneyPathTests 20 runs.
4. Wiki text for guided money modules, council, black-box QA, ticks, CHANGELOG, docs/ rebuild, advisor final review, mark ready.

For council
- Bounce candidates include opening-balance lines; a bounce now blocks reversing that entry (may block re-saving opening balances).
- Screen differs from mockup: added date, bank account, fee account and income account fields; deposit "Held in" is a note (always 2500); Status and "What now?" selects added for follow-ups; fee account default is picked by name.

Notes
- TD-329 backlog row has status and role columns swapped.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
