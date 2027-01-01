# W17 resume (fifteenth run, 2027-01-01, stopped to stay under the 8M cap)

Done this run
- BG-380 screens (`features/loan-payment/`): loan split, card payment (never split), card interest. Mockup `#loan` updated, marked "changed after approval".
- BG-380 backend: optional `interestAccountCode`, `interestAccounts` (6340/6350 sole proprietor, 5700 S corp), loan `balance` (an overpaid loan shows 0).
- Commit `6669ea2b`, pushed. 51 GuidedMoney/LockGuardWalk tests and 422 frontend tests pass; lint and tsc clean.

Left, in order
1. test:layout for card-payout and loan-payment. It needs the backend on 127.0.0.1:8080 (`--data-folder <temp folder>`, Development) with books set up, plus `npx vite --port 5173`. Without the backend it says "data did not load". The full run passes the 10-minute limit: run only the new screens.
2. BG-379 leftover: check a reversed split row can be split again. Then tick BG-379 and BG-380.
3. BG-378, then BG-376.
4. Vitest for papers reload after a refusal; confirm the Dec 31 / Jan 1 clock tests and decisions 1-3 tests exist.
5. Wiki page text for the guided money modules (only hashes are fresh).
6. Full suite, CI, council, black-box QA, ticks, CHANGELOG, docs/ rebuild, advisor final review, mark ready.

Notes
- `/verify` ends UNMAPPED: no `.gstack/pregate.json`.
- Loan interest posts to 6340 or 6350 (sole proprietor) or 5700 (S corporation).
- Card interest duplicate check: posted entry on the statement date crediting the card and debiting an expense account named "interest". Amount not compared.
- Screen differences from mockup. Card payout: "Post new entry" adds date and account fields; fee account read-only; bank line picker has no 3-day filter. Loan: heading is "Record a loan or card payment"; list offers "New loan"; new-loan balances show a dash.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
