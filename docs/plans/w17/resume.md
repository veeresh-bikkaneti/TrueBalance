# W17 resume (sixteenth run, 2027-01-01, stopped at 80% of the 8M cap)

Done this run
- Fixed the red Windows check: card split entries are read through `Application/Ledger/FlowEntryReads.cs` (f0f94fc5). Re-split after reversal test added.
- Card payout bank-line picker lists only same-amount lines, label as the mockup (5417b188). 423 frontend tests, lint, tsc passed.
- BG-378 backend, four cases: `Application/GuidedMoney/CustomerMoneyUseCases.cs`, routes `/api/guided/customer-money/*`. 74 boundary and guided tests pass.

Left, in order
1. BG-378 backend gaps against the mockup: deposit "Mark as earned" (2500 to income, once), bounced payment "Original deposit" pick, chargeback "Won, money returned". Bank-line option is tested on bounced payment only. Fee account label: mockup says "6200 Other Deductions", sole-proprietor books call it "Other Expenses".
2. BG-378 screens. Request shapes: `{date, customer|description, amount, bankFee|fee|salesTax, salesAccountId|feeAccountId, bankAccountId, entry}`; check the records in CustomerMoneyUseCases.cs.
3. BG-376 (payroll year-end totals and paying payroll taxes).
4. test:layout for card-payout, loan-payment and the new screens only. Backend on 127.0.0.1:8080 (`--data-folder` under .claude-tmp, Development) with books set up, plus `npx vite --port 5173`. Then tick BG-379 and BG-380.
5. Vitest for papers reload after a refusal; confirm the clock tests and decisions 1-3 tests exist; flaky MoneyPathTests 20 runs.
6. Wiki page text for guided money modules, full suite, CI, council, black-box QA, ticks, CHANGELOG, docs/ rebuild, advisor final review, mark ready.

Budget notes
- One cheaper-tier worker costs about 1.1M to 2.5M with cached reads (the BG-378 backend worker: 44 tool calls against a 22-turn limit). Size the next cap for that.

Notes
- gstack `/verify`: repo is untrusted for `gstack-checks` and has no `.gstack/pregate.json`; tests were run directly.
- Loan interest posts to 6340 or 6350 (sole proprietor) or 5700 (S corporation).
- Screen differences from mockup. Card payout: "Post new entry" adds date and account fields; fee account read-only; the 3-day window is checked by the server against the bank line's own date, the screen narrows by amount. Loan: heading "Record a loan or card payment"; list offers "New loan"; new-loan balances show a dash.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
