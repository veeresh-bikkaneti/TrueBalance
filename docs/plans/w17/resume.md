# W18 resume (fifth run, 2027-01-02, stopped at about 6.5M of the 10M cap: the next panel slice would not fit under 8M)

Done and pushed: owner merged main in (conflicts resolved); published board rebuilt; shared example panel on payroll run,
bank column step and journal entry (mid-tier review ACCEPT; /verify UNMAPPED); wiki updated. All 7 CI checks green on a190a969.

Left, in order
1. Browser look at the panel at 800px, zoom, light and dark. Review note: when stacked, a lit box may scroll out of view.
2. Wire the panel into the other data entry screens (`w18-screen-audit.md`), a few screens per slice.
3. BG-376 tick, then the rest of item 4 in the fourth-run block below.

Owner to confirm (from run 4): the whole Android card is gone; the donut center says "done", mockup said "delivered".

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W18-windows-100-final-local.md in the main checkout, and continue PR 239 with a new cap."

---

# W18 resume (fourth run, 2027-01-02, stopped at about 7.2M of the 10M cap)

G0 answers (owner): A yes, B yes, C yes, D1 keep Tax year, D2 keep Q1-Q4, D3 change, E yes. Do not ask again.

Done and pushed: expense layout (side menu went under a wrapped top bar), layout widths check, payroll preview mask,
loan amount borrowed and link offer, Windows donut. /verify: tests pass, verdict UNMAPPED.

Left, in order
1. `gh pr checks 239`; fix red.
2. Example panel (G0 section B; not started).
3. Full `npm run test:layout` (only expenses-edit and expenses-delete rerun after the menu fix).
4. BG-376 tick, BG-380 recheck, BG-378, TD-343 (only the menu offset and scroll are done; 761px not checked), TD-341,
   TD-342, TD-098 table, council, QA, review, CHANGELOG, docs/ rebuild, mark ready. TD-096 waits on PR 215.

Owner to confirm: the donut work also removed the whole Android card (not only its ring); center says "done", mockup said "delivered".

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W18-windows-100-final-local.md in the main checkout, and continue PR 239 with a new cap."

---

# W18 resume (third run, 2027-01-02, stopped to wait for the owner's G0 answer, about 6.9M of the 10M cap)

Head: this note's commit on `feat/w17-windows-100-b` (PR 239, draft). main 7c162b7b is already in (nothing to sync).

Done
- Asset-link refusal (1d8aa2a6): route test red then green, 21 loan tests. /verify: 624 tests, exit 0, verdict UNMAPPED.
- G0 page `docs/mockups/w18-review.html` (d9a9f186), council of four run once, fixes applied. Waiting for the owner's OK.

Left, in order
1. `gh pr checks 239` (backend, frontend, windows were pending).
2. After G0 OK: donut (D3); shared example panel; expense dialog fix then `git apply docs/plans/w17/layout-widths.patch`;
   payroll extras and confirmation mask per the answers; `git apply .scratch/w18/loan-screen.patch` AND add what it lacks:
   the match offer (Link it / Book a new one) as drawn in G0 section E. A bank-line match is SHOWN and refused, never hidden
   (hiding it would let the user book the asset twice). The asset select lists accounts, the link needs an entry id.
3. No OK needed: BG-376 check and tick (after payroll answers), BG-380 recheck, BG-378, TD-343, TD-341, TD-342,
   TD-098 table, council, QA, review pass, wiki, CHANGELOG, docs/ rebuild, mark ready. TD-096 waits on PR 215.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W18-windows-100-final-local.md in the main checkout, and continue PR 239 with a new cap. G0 answers: <yours>."

---

# W18 resume (second run, 2027-01-02, stopped at about 8.9M of the 10M cap, past the 8M stop line)

Head: this note's commit on `feat/w17-windows-100-b` (PR 239, draft). All 7 CI checks green on 2ead71ae. main 7c162b7b is already in.

Done
- Payroll diff reviewed, wiki updated. Found: a 13-19 digit confirmation number that passes the card checksum is saved as
  `[CARD ****nnnn ...]` while the preview shows it in full. Masker left as is; put it on the G0 page as a question.
- Asset-link vote (2/2): refuse the link when an imported bank line paid for the asset (votes.md). NOT built.
- Layout check widened to every screen, light and dark: saved as `docs/plans/w17/layout-widths.patch`, not applied because
  28 runs fail and CI runs the script. Failures (`w18-layout-failures.txt`): expenses edit and delete only, "overlap INPUT".

Left, in order
1. Build the asset-link refusal (LoanPaymentUseCases.cs, `ForAsset` case) with a route test that fails without it.
2. G0 page `docs/mockups/w18-review.html` (NOT started): donut; example panel on three screens; layout fixes for the expense
   dialogs; payroll Tax year select and Q1-Q4; confirmation number question; loan "Amount borrowed" field and asset-link offer.
   Loan screen change is in `.worktrees/w17/.scratch/w18/loan-screen.patch` (apply after the owner's OK).
3. Confirm BG-376 Done-when, tick (waits on G0). Recheck BG-380, which the PR title does not mark "part".
4. Fix the expense dialogs after G0, then `git apply docs/plans/w17/layout-widths.patch`.
5. BG-378, TD-341/342/343, TD-098 table, lane F, lane G, council, QA, /review, /verify (UNMAPPED so far), wrap-up.
   TD-096 waits on PR 215. CHANGELOG and docs/ rebuild not done.

Notes: `OfflineCPA/frontend/data/` is untracked test data, never `git add -A`. Read the token meter while helpers run;
cached tokens count and grow fast.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W18-windows-100-final-local.md in the main checkout, and continue PR 239 with a new cap."

---

# W18 resume (first run, 2027-01-02, stopped at about 7.6M of the 10M cap, before the 80% line)

Done and pushed on PR 239 (draft)
- Lane E: title and body follow the board stage rules (checked with boardStages.ts).
- D1 backend (cc10312c): optional `BorrowedAmount`, refusal when under the principal, link an already booked asset. 20 loan tests.
- D2 payroll screen: Balance column, confirmation number (kept in the entry memo), Export CSV. Worker's report: 30 backend + 8 screen tests, tsc and eslint clean. Diff NOT reviewed by me.
- Screen audit: docs/plans/w17/w18-screen-audit.md (22 screens, 21 with data entry, 0 with a filled example).
- /verify: tests exit 0, verdict UNMAPPED (main has no .gstack/pregate.json).

Left, in order
1. `gh pr checks 239`; fix red. Review the payroll diff. Confirm BG-376 Done-when and tick it.
2. G0 page `docs/mockups/w18-review.html` (NOT started): donut; example panel + layout fixes; payroll Tax year select and Q1-Q4; loan "Amount borrowed" field; loan asset-link offer. Loan screen change is ready in `.worktrees/w17/.scratch/w18/loan-screen.patch` (`git apply` after the owner's OK).
3. Money council question: linking an asset moves the credit to the loan. If an imported bank line paid for it, the bank balance drifts from the statement. Refuse that case?
4. BG-378, then lane B (TD-341, 342, 343), C (Dependabot table), F, G, council, QA, wrap-up. TD-096 waits on PR 215 (open).
5. Not updated: wiki (anchors stale), CHANGELOG, docs/ rebuild.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W18-windows-100-final-local.md in the main checkout, and continue PR 239 with a new cap."

---

# W17 run 24 (2027-01-02)

- CI on 9bd70af9: all 7 checks green.
- "Date borrowed" field and the deposit double-count fix: done, with route and screen tests. The run 23 "Do first" items 1-3 below are closed.
- Still open, owner call: the deposit search uses the balance before this payment, which can differ from the amount borrowed.
- Still open: the "asset" choice can book an asset that is already in the books.

# W17 paused by owner (run 23, 2027-01-01, near 6.5M of the 8M cap)

Owner approved: add a "Date borrowed" field to the loan screen, fix the double-count bug, test it. NOT started: no code changed.

Do first
1. `LoanPaymentInput` gets `DateOnly? BorrowedOn` (endpoint too, GuidedMoneyEndpoints.cs near lines 20 and 229). Required for
   "bank" and "asset" in `PlanBorrowing` (LoanPaymentUseCases.cs), not after the payment date, inside the tax year;
   it dates the borrowing entry. "before" stays as is, no field.
2. LoanForm.tsx: date field for those two choices; the imported-line search (`candidateQuery`) uses it, not the payment date.
3. Tests: LoanPaymentRouteTests (`Payment(...)` helper; an imported deposit weeks before the payment is counted once),
   LoanPaymentScreen.test.tsx (field sent; the four-null save body gains it).
4. Check after: the deposit search uses the balance before this payment, which differs from the amount borrowed if
   earlier payments exist. That can still miss a deposit. Decide with the owner.

Then: the run 23 list below (CI on 353af8e9 was: roadmap, wiki, ai-trailer, GitGuardian pass; backend, frontend, windows pending).

---

# W17 resume (twenty-third run, 2027-01-01, stopped near 5.9M of the 8M cap, cached and helpers counted)

Done
- CI fix (DPAPI only on Windows) pushed at ace0af4a; new test fails without it on Linux, passes with it.
- BG-376 backend pushed at 8e993270 (62 payroll, lock-guard and SQLite tests passed). Screen built by a worker.
- Loan borrowing choices built (12 route tests by the worker's report).
- Head after screens: a52a498fb8ec8a5ac741b63b5071af00a26d02b0. Checks: 620 tests and npm run build pass; verify verdict UNMAPPED. CI on 8e993270 when read: backend=pending frontend=pending windows=pending GitGuardian Security Checks=pass ai-trailer=pass roadmap=pass wiki=pass 

Left, in order
1. `gh pr checks 239`; fix anything red. `npm run test:layout` not run locally on the new screens.
2. Loan bug (found in review, not fixed): the "into a bank account" deposit uses the PAYMENT date, and the
   imported-line search looks within 3 days of it, so an earlier imported deposit is missed and counted twice.
   Needs a borrowed-on date field (owner OK, mockup change). Also check the "asset" choice cannot double an asset already booked.
3. Payroll screen vs mockup: no Balance column, no confirmation number, Export disabled, added Tax year select,
   Q1-Q4 choices. Decide, then fix. Do not tick BG-376 or BG-380 yet.
4. wiki/entities/windows-app.md cites ci.yml#L128-L144 for the exe-alone self-test; it now lives near L176-L190 (anchor rule forbids hand moves).
5. BG-378: compare with mockup, four cases tested, council, QA. Then the older list (run 22, item 5).

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue PR 239 with a new cap."

---

# W17 resume (twenty-second run, 2027-01-01, stopped at about 5.1M of the 6M cap, cached reads counted)

Done
- CI on 877a87b5: frontend and wiki red, other five green.
- Frontend cause found: on Linux the data-folder setting forced the DPAPI key store, so the host aborted. Fix is UNCOMMITTED here: BackendHost.cs (ProtectKeyFile = OperatingSystem.IsWindows()), new tests/TrueBalance.Tests/Hosting/DataFolderHostTests.cs, ci.yml prints the head of backend.log. Reproduced in a Linux container; new test passed on Windows. test:layout not run; /verify not run (commands not trusted).
- Loan section copied into docs/mockups/w17-guided-flows.html, marked approved. NOT built yet.

Left, in order
1. Owner says yes to `gstack-checks trust` (or passes --allow-repo-commands); run /verify; commit the CI fix; `wiki_lint.py --refresh` (7 stale, after all code edits); push; `gh pr checks 239`.
2. BG-376 in .worktrees/w17/.worktrees/bg376 (uncommitted migrations + PayrollUpgradeTests; worker stopped mid-task, check ZzDiag.cs and any temporary catch or moved migration files first). Prove the 500 cause, 8 PayrollYearRouteTests, payroll tests, LockGuardWalk, upgrade test, cherry-pick -n bbb4e185 and the new commit, then the screen with "Record a payroll run".
3. Loan flow from the approved mockup block: three "when did you borrow it" choices, each balanced, 2100 never debit, balance not less than the principal, no double-counted deposit. Add to BG-380's tests.
4. BG-378: screen already exists (756ace67); compare with mockup, confirm four cases tested, council, QA, tick.
5. Older list: Vitest papers reload, clock and decision 1-3 tests, MoneyPathTests 20 runs, wiki, council, black-box QA, CHANGELOG, docs/ rebuild, advisor review, mark ready. TD-096 waits on PR 215. TD-341/342/343 open.

QA safety: always set TRUEBALANCE_DATA_FOLDER to a temp folder. `OfflineCPA/frontend/data/` and `data/` (main checkout) hold dev vault files; left in place.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue PR 239 with a new cap."

---

# W17 resume (twenty-first run, 2027-01-01, stopped at about 5.4M of the 6M cap, cached reads counted)

Done and pushed
- CI on dd18c1f5: 7/7 green. BG-379 and BG-380 ticked.
- Safety guard (6d93af05): tests and layout/Cypress scripts refuse to run without a throwaway TRUEBALANCE_DATA_FOLDER. Only the guard, Hosting, Sqlite and SelfTest tests ran (76/76). Full suite, layout, Cypress and CI on the new head not checked.
- Board (950d8419): TD-341, 342, 343 (Must), TD-344 (Later), drafts and W-9 mockup sections copied from the prompts zip (the notes folder has no such file), all approved. Windows meter 305 of 312.

Left, in order
1. `gh pr checks 239`; fix anything red from the guard.
2. BG-376: a worker was stopped mid-task. Look at `git -C .worktrees/bg376 status` and diff first; there may be a temporary diagnostic to remove. Then: exception for the 500, fix, 8 PayrollYearRouteTests, payroll tests, LockGuardWalk, upgrade test, cherry-pick -n, then the screen ("Record a payroll run").
3. BG-378: council, QA, tick.
4. The older list below, items 4 and 5.

Open for the owner
- A loan first seen through a payment shows 2100 as a debit balance: the borrowing is never recorded. Record it?
- `OfflineCPA/frontend/data/` (untracked, here) and `data/` (main checkout) hold dev vault files from runs without the variable. Left in place.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md, and continue PR 239 with a new cap."

---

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
