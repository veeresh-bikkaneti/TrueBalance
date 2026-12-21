# W1d fix: QA round 2 findings (BG-148..BG-163), cloud session

Repo veeresh-bikkaneti/TrueBalance, branch `fix/w1d-qa-round2` off main bfb02f9 (PR 161 merged). One draft PR.

## Budget
Hard cap 200k tokens, estimate 160k, stop at 185k and report. State cap and estimate in your first line. Report tokens, turns and cost per milestone; write "Data not available." where you can't measure. Reviewer seats cost far more than their brief suggests here: one combined reviewer pass, capped at 40k.

## How to run this
- pstack: sharpen, statechart (fresh books -> paper inbox -> preview -> pick bank account -> add -> Post all -> register -> reports -> export to disk -> lock year -> mileage refused), swarm, architect, arena, how, tdd (narrow regression only, just enough to clear the gates). Run unslop on all prose.
- `/dyl-mode`: root causes over symptom patches. Its Algorithm step may cut how something is built, never a decision below, a gate or a safety rule. `/dyl-review` normal mode. `/dyl-ready-pr` for conflicts and CI only.
- Cheaper-tier helpers build in parallel by area (backend, frontend, desktop host). The main session plans, integrates and verifies only.
- Consult the architect seat for decisions; don't stop to ask Veeresh. Stop only at the cap or the end report.
- If the cloud session lacks .NET 8, install it (repo pins it in global.json).

## Why the gates missed these (read first)
Every test so far starts from books that already have postings. The QA run starts from **fresh books**, the way a real user does. Every fix below gets at least one test that starts from fresh seeded books with zero postings, and exports get a test that checks a file exists on disk, not that a message showed.

## Findings (W1c round 2 on bfb02f9, run 50436113695, all [Tested] by the QA run)
| ID | Sev | Title |
| --- | --- | --- |
| BG-148 | P0 | "Bank account for these lines" omits 1000 Operating Checking and 2300 Credit Card Payable, blocking statement imports, splits and reconciliation |
| BG-149 | P0 | Download CSV, Download XLSX and Build CPA packet write zero files to disk while saying "saved" |
| BG-150 | P0 | Mileage log accepts a 2026-02-04 trip while all of 2026 is locked |
| BG-151 | P0 sec / P2 | Paper inbox preview shows unmasked account suffixes (acct 4412, acct 8821) |
| BG-152 | P0 own / P1 | Manual mileage silently requires odometer and leaks a raw .NET ArgumentOutOfRangeException (Parameter 'miles') |
| BG-153 | P0 own / P1 | Accounting basis toggle is label-only; unpaid 2000 Accounts Payable still counts on Cash basis |
| BG-154 | P1 | Schedule C shows "Ready for your CPA" on unlocked $0.00 books with 2 unimported CSVs; Close the year ignores the paper inbox |
| BG-155 | P1 | Default 1008x681 window overflows on Journal entry; sticky footer covers 4 screens |
| BG-156 | P1 | 518-char unbroken Business purpose blows out the Mileage table and hides Add a trip |
| BG-157 | P1 | JE / Opening balances treat -25.00 and 12.345 as $0.00 with no error; 12.345 miles rounds silently |
| BG-158 | P1 | Setup step 4 lacks "Continue: Home"; paper detail lacks "Back to inbox" (Esc jumps to ledger); Enter on a Ready paper does nothing |
| BG-159 | P1 | Card CSV preview shows a false balance warning on a valid rising card balance |
| BG-160 | P1 | Register running balance computed top-to-bottom on a newest-first sort |
| BG-161 | P1 | Audit log masks a trip UUID as an account number, prints raw "DraftCreated", omits month/JE detail on lock/post/reverse, logs no exports |
| BG-162 | P2 | GL and drill-down show 36-char GUIDs clipping STATUS; reversal reuses JE-1 number; Balance sheet lacks "As of" |
| BG-163 | P2 | Polish: no dark mode toggle, truncated "Jan 3" hint, Trip log CSV missing from templates, Add account lacks tax line and accepts "ABC", no Duplicate pill, Lock 2026 stays enabled |
Also from the CPA seat: a $750 1099-NEC contract labor payee over $600 isn't flagged (already Rel3), and 47 business miles never reach Schedule C Part IV (already TD-083).

## Decisions already made (architect, Dec 19)
1. **BG-148 root cause [Tested, read the code at bfb02f9]:** `PapersScreen.tsx` fills the bank list from `GET /api/ledger/balances`, and `EfLedgerStore.GetAccountBalancesAsync` only returns accounts that have postings. Fresh books have none, so the list is empty of 1000 and 2300. Fix: fill it from the chart (`/api/ledger/accounts`), active accounts whose `AccountKind` is bank/cash or credit card (the explicit kind from PR 161). Test from fresh books. Sweep every other picker that reads `/balances` for a list of accounts.
2. **BG-149:** find the root cause in the desktop host (likely the embedded browser's download handling for blob links; [Inferred]). The fix must put the file on disk and the message must name the real folder and file. "Saved" shows only after the file exists. Add a test that checks the file on disk, plus one in the windows CI job if it can run there. Log every export in the audit log (part of BG-161).
3. **BG-150:** one period-lock guard that every write path calls (journal, papers, mileage, opening balances, any other). Add a test that lists every write endpoint and fails if one skips the guard.
4. **BG-151 (secure option, decided):** the preview masks account numbers the same way the rest of the app does. Masked by default, no reveal in preview.
5. **BG-152:** miles alone is enough; odometer is optional, and if both are given they must agree. One API error mapper so no raw exception text reaches the screen anywhere; plain message instead.
6. **BG-153 (honest option, decided):** remove the Cash/Accrual toggle. Reports show the basis chosen at setup. If the basis is cash and Accounts Payable or Receivable has a balance, the reports and Schedule C show a plain warning ("You have bills or invoices recorded as unpaid. On cash basis they count only when paid. Your preparer can adjust.") and Schedule C stays "Draft". Real cash conversion goes on the board as Rel3. Update README and wiki wording to match.
7. **BG-154:** "Ready for your CPA" needs the year locked, no unmapped accounts, and no unimported papers in the inbox. Close the year lists unimported papers and won't lock until each is added or left out on purpose.
8. **BG-155..BG-161:** fix each with a narrow failing-first test. BG-157: negative and over-2-decimal amounts get a visible error, never a silent $0.00 or rounding. BG-160: running balance follows posting order whatever the sort.
9. **BG-162, BG-163:** board as Later, one line each. Don't build.

## Work
1. Add BG-148..BG-163 to docs/backlog/backlog.md with severity and Plan tags (W1d for this PR, Rel3, Later). Add TD-087 and TD-088 from the W1c report as written there.
2. The P0s first (decisions 1-6), then the P1s.
3. Extend MoneyPathTests (or add one beside it) to start from fresh books and go CSV paper -> preview -> pick 1000 from the list -> Post all -> register -> trial balance -> Download CSV file on disk.
4. Board: tick each fixed item with file or test proof. All six CI checks green, mark the PR ready. Don't merge; Veeresh merges.

## Report (pstack:teach + i-have-adhd)
One-line verdict, then 3-5 bullets: head SHA, CI, root causes (tag each [Tested] or [Inferred]), what's left. Tokens, turns and cost. One question at the end only if a decision is truly Veeresh's.
Never name a vendor or an AI model in commits or the PR. Recordkeeping support only, not tax or legal advice.

## QA harness note (round 10)
- A QA round writes its test passphrase to a git-ignored `roundN/.secret/pass.txt` so a later round can reopen the same test books.
