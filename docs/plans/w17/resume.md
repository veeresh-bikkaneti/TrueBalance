# W17 resume (seventeenth run, 2027-01-01, stopped by the worker spending rule, about 4.6M of 8M)

Done this run
- BG-378 backend gaps: deposit "Mark as earned", bounced "Original deposit" pick, chargeback "Won", bank-line tests. Full backend suite 1550 passed, 2 skipped.
- Shared change for council: `MoneyEventPosting` now drops links of reversed entries before posting (`BookLinking.ClearReversedLinksAsync`).

Left, in order
1. BUG (Must, fix before screens): a held deposit that bounced is still listed as held and can be marked earned (`CustomerMoneyUseCases.cs` ~line 96). Fix: a bounce of a held deposit debits 2500 (not 1100 or income), held list excludes bounced, refuse the bounce if already earned. Add a route test.
2. Council questions: reversing a source after its follow-up posted is not blocked; bounce candidates are every money-in bank line (opening balance, loan).
3. BG-378 screens. Request shapes are the records in CustomerMoneyUseCases.cs; new routes `deposit-earned[/preview]` `{date, depositEntryId, salesAccountId}`, `chargeback-won[/preview]` `{date, chargebackEntryId, bankAccountId, entry}`, bounced payment needs `originalEntryId`; overview adds `bounceCandidates`, `heldDeposits`, `openChargebacks`. A "new" follow-up is refused as a possible duplicate when a free bank line matches, so offer "use the bank line". Fee account default: 6300 sole proprietor, 6200 S corporation.
4. BG-376 (payroll year-end totals and paying payroll taxes).
5. test:layout for card-payout, loan-payment and the new screens only. Backend on 127.0.0.1:8080 (`--data-folder` under .claude-tmp, Development) with books set up, plus `npx vite --port 5173`. Then tick BG-379 and BG-380.
6. Vitest for papers reload after a refusal; confirm the clock tests and decisions 1-3 tests exist; flaky MoneyPathTests 20 runs.
7. Wiki page text for guided money modules, full suite, CI, council, black-box QA, ticks, CHANGELOG, docs/ rebuild, advisor final review, mark ready.

Budget notes
- One cheaper-tier worker costs about 1.1M to 2.5M with cached reads (the BG-378 backend worker: 44 tool calls against a 22-turn limit). The run-17 gaps worker cost about 4.1M against a 25-call limit: give screens one slice per worker. Size the next cap for that.

Notes
- gstack `/verify`: repo is untrusted for `gstack-checks` and has no `.gstack/pregate.json`; tests were run directly.
- Loan interest posts to 6340 or 6350 (sole proprietor) or 5700 (S corporation).
- Screen differences from mockup. Card payout: "Post new entry" adds date and account fields; fee account read-only; the 3-day window is checked by the server against the bank line's own date, the screen narrows by amount. Loan: heading "Record a loan or card payment"; list offers "New loan"; new-loan balances show a dash.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
