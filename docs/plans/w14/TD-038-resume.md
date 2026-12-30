# TD-038 resume (stopped 2026-12-30: token cap exceeded after the screen build)

## Done
- Server, then the screen (/estimated-tax) by one builder. Owner approved rulings 3 and 5.
- Builder's own results, not rerun by the orchestrator: tsc and lint exit 0; tax-payments tests 7 passed; full vitest 357 passed, 1 failed (RecurringScreen 5s timeout, passes alone); test:layout passed, 0 overlaps.

## Left
1. Run /verify (skipped at the cap). Rerun the backend suite on a fresh log.
2. Tests for Change, Delete, Attach confirmation; Attach not tried in a browser.
3. Help lines dropped for lack of an IRS source: "It is not a business expense." (two lines), "never offered 5600", "(counts toward no quarter)". Source them or leave them out.
4. Council, server QA with a temp folder (never the exe), board tick, TD-330, CHANGELOG, docs rebuild in Docker, wiki.

## Report as mockup differences
No 1099 row; "Add shareholder name" input; Add payment is a button, not details; S corp shows only the company account matching "Paid to"; state list includes 5600; household picker is one checkbox (ruling 5); extension shows "No quarter"; menu in main section (no year-end section).

## Note
`git merge-base` is blocked by the `git merge` deny rule; use `git log HEAD..origin/main`.
