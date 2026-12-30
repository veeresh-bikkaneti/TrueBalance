# TD-038 resume (stopped 2026-12-30, second window: about 2.3M of 3M, stop line 2.4M)

## Done
- Server: 9672d05, then the fix commit (PaperId check, CsvCell reuse, linked-change and locked-period tests).
- Full backend suite before the fixes finished: 1388 passed, 0 failed, 3 skipped. After the fixes: targeted tax payment and report tests passed: Passed:   192.

## Left, in order
1. Screen: a builder was stopped partway. The wip commit is unverified: not typechecked, not tested.
   Its findings: there is no yearEnd value in RouteSection (use main, or add the section);
   cross-feature imports are banned, so the paper upload call must move to shared/; export returns a raw file.
2. Screen test, typecheck, lint, add /estimated-tax to the layout check, test:layout.
3. IRS sources for the help lines (Schedule C instructions line 23; Form 1120-S instructions) in docs/research/verified-facts.md.
4. Council, black-box QA, board tick, row TD-330 (backup summary counts no newer tables), CHANGELOG, docs/, wiki.

## Owner to confirm
- Ruling 3 (editing a linked amount) and ruling 5 (household bank-entry picker is not in the mockup).

## Resume
"Read docs\W14d-estimated-tax-payments-local.md and .worktrees\w14d\docs\plans\w14\TD-038-resume.md, then continue with a new cap."
