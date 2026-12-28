# Council review: W11 screen mockups (PR 212), 2026-12-27
**AI review, not a professional's sign-off.** Recordkeeping only, not tax or legal advice. Seats: CPA, bookkeeper, IRS, design and UX copy, then a Truth Finder.
**Tally:** 28 seat votes on seven screens: 21 OK with changes, 7 Redo, 0 plain OK. Ruling: 5 OK with changes, 2 Redo (TD-040, TD-055). Index page: OK. None is ready to build as drawn.
Redo means the flow or structure must change. OK with changes means fields and states are added to the same layout. Votes are C (CPA), B (bookkeeper), I (IRS), D (design).

| Screen | Verdict | Seat votes | Top changes |
|---|---|---|---|
| TD-037 Shareholder register | OK with changes | C, B, I, D: changes | Dated ownership; loans and repayments; saves post to the ledger once |
| TD-038 Estimated tax | OK with changes | C, B, I, D: changes | Whose tax; Federal and State totalled apart; what "Paid from" posts |
| TD-039 Fixed assets | OK with changes (large) | C Redo; B, I, D changes | Date acquired and Form 4562 facts; link to purchase entry; S corp asset account |
| TD-040 Home office, reimbursements | **Redo** | B, I, D Redo; C changes | Split in two; sole proprietor never reimburses themself |
| TD-043 1099s received | OK with changes | C, B, I, D: changes | Box amounts and tax withheld; link deposits; explain 1099-K gross |
| TD-055 Household books | **Redo** | B, D Redo; C, I changes | Draw it on the real Expenses screen; bank payments; no kind switch |
| TD-094 Rules and recurring | OK with changes | D Redo; C, B, I changes | "Paid from"; check for duplicates before posting; reorder, edit, stop, undo |

## Fact Ledger
All IRS URLs start with https://www.irs.gov and were fetched and read on 2026-12-27. All are one publisher, so n/n counts documents, not independent sources. Seats citing the same page count once.

| ID | Claim | Ruling | Tag | Source |
|---|---|---|---|---|
| F1 | Ownership is weighted by days held; K-1 reports shares at start and end | Holds | [High 1/1] | /instructions/i1120s |
| F2 | Stock basis and debt basis are figured separately; K-1 shows loan balances and repayments (16E) | Holds | [High 3/3] | /instructions/i7203, i1120s, i1120ssk |
| F3 | Unequal distributions are an error | Downgraded to a warning. The rule is about identical rights, not each payment | [High 1/1] rule | /instructions/i2553 |
| F4 | S corporation estimates are due Apr, Jun, Sep, Dec 15; the owner's 4th is Jan 15, 2027 | Holds | [High 2/2] | /instructions/i1120s, /publications/p505 |
| F5 | Prior-year overpayment can be applied to an estimate | Holds | [High 1/1] | /pub/irs-pdf/f1040es.pdf |
| F6 | 100% special allowance needs acquired and placed in service after Jan 19, 2025 (40% may be elected) | Holds | [High 1/1] | /instructions/i4562 |
| F7 | Video and photo equipment is listed property; records need business and total use. 50% or less loses section 179 and the special allowance | Holds, except where used only at a regular business establishment | [High 2/2] | /publications/p946, /instructions/i4562 |
| F8 | Simplified home office: $5 per sq ft, 300 max, month counts at 15+ days | Holds | [High 1/1] | /publications/p587 |
| F9 | An accountable plan covers an employee's expenses; substantiating within 60 days is a safe harbor | Holds. "Written" plan is not stated there: struck from copy | [High 1/1] | /publications/p463 |
| F10 | A receipt is not required under $75 (not lodging) | Holds for travel-type rules. Amount, date and purpose are still needed | [High 1/1] | /publications/p463 |
| F11 | NEC, MISC, K and INT each have federal tax withheld (box 4) | Holds | [High 3/3] | /instructions/i1099mec, i1099k, i1099int |
| F12 | 1099-K is gross, before fees and refunds | Holds | [High 1/1] | /instructions/i1099k |
| F13 | NEC total above Schedule C line 1 needs a statement | Holds, narrowly: only when higher, Schedule C | [High 1/1] | /instructions/i1040sc |
| F14 | Gifts of $250 or more need the charity's written acknowledgment | Holds | [High 1/1] | /publications/p526 |
| F15 | Business expense posting refuses without a purpose, household included | Holds | [Tested] | src/Application/Expenses/Expenses.cs:221, Domain/Entities/ExpenseRecord.cs:80 |
| F16 | No debit or check choice; "Business card" credits only liability accounts and is the only choice matched to imports. "Cash" from checking is not matched | Holds, stronger than stated | [Tested] | ExpenseMatcher.cs:61-71, frontend/src/features/expenses/ExpensesScreen.tsx:58-61 |
| F17 | Setting up again with another kind keeps the old kind and adds the other chart | Holds (TD-109) | [Tested] | Infrastructure/Services/JsonChartOfAccountsSeeder.cs:56-115 |
| F18 | S corp chart has 1510 Accumulated Depreciation but no fixed-asset cost account | Holds | [Tested] | Infrastructure/Seed/s-corporation.json |
| F19 | 3300 is distributions | True for S corp only. In sole proprietor books 3300 is Owner Contributions and draws are 3200. Post by account kind, not number | [Tested] | Infrastructure/Seed/*.json |
| F20 | A link table (VendorPayment) and a "pay me back later" liability already exist to copy | Holds | [Tested] | Application/Vendors/VendorPayments.cs, Expenses/Expenses.cs:129 |

**Struck or downgraded:** block or exclude a no-receipt item as "not substantiated" (F10); approver and signature lines as a Must (no source, now Should); "Submitted on" as a Must (safe harbor, now Should); unequal distributions as a Must (F3); NEC difference note as a Must (F13); per-month area and home-cost categories as Musts (Should); household giving prompt as a Must (Should); the design copy "Switch to Household? ... Nothing is deleted" (F17: the kind would not change); "written rule" in the accountable plan copy (F9); auto-suggesting the quarter (conflicts with the screen's "you choose", see CPA questions).

## Change lists
### Every screen (fix once)
1. Must: one tax-year picker, carried into exports. [Inferred]
2. Must: money posts once. Offer "Use an entry already in books" (same amount within 3 days) or "Post new entry"; tags link to the entry, and totals skip reversed entries. [Inferred, F20]
3. Must: draw empty, error, saved, edit and delete states. "No payments yet. Record your first payment below." "Enter an amount, like 1500.00." "Choose the date you paid." "Payment saved." "Delete payment?" with "Delete payment" and "Keep payment".
4. Must: new forms start blank with "Choose one" (no preset Q4, amount or shareholder).
5. Should: dates like "Apr 10 2026"; "Amount ($)" with a decimal keypad; group these screens under "Year-end records"; add button at the top of each list; check table roles in card view. CSV exports carry year, books type and "entered by you, not calculated".

### TD-037 Shareholder register
1. Must: draw "Add shareholder": name, ownership %, "Ownership from" date, stock basis. Keep history; test 100% on every date. Error: "Ownership adds up to 90%. Check each owner's share."
2. Must: split "Put in this year" into Capital contributed, Loaned to company, Loan repaid, with loan balance at start and end. Capital posts to 3000, loans to 2400.
3. Must: Save posts to Shareholder Distributions, tagged to the owner, or links an existing entry. Totals tie to the account; show "Not assigned to an owner: $x".
4. Should: warn when distributions are out of proportion; show wages paid beside distributions; say "Cash distributions"; rename "Basis at end of year (entered)" to "Basis at year end" and label it stock basis.
5. Should: caption "Basis is what you or your preparer type in (Form 7203). TrueBalance does not calculate it." Drop the repeated 100% tile.
### TD-038 Estimated tax payments
1. Must: add "Who it is for" (you, spouse, a shareholder, the company) and state name; total Federal and State apart.
2. Must: say what saves: sole proprietor business bank posts to Owner Draws; S corp owner's tax posts as that shareholder's distribution; personal account records only. Never an expense.
3. Must: allow linking an imported IRS or state debit. Give household books their own bank accounts.
4. Must: add payment type "Overpayment applied" (F5).
5. Should: "Confirmation number" field, "Attach confirmation", column "Proof" ("In paper inbox" / "None attached"); extension payment type that counts toward no quarter; "Quarter it counts toward"; "IRS (federal)" or "State".
### TD-039 Fixed-asset register
1. Must: add date acquired (never defaulted), asset class, recovery period, convention, method (200% DB, 150% DB, straight line, Not set), section 179 amount, special allowance, prior depreciation from preparer.
2. Must: "Listed property?" tick and business use per year (business and total units), "Written log kept?". Warn at 50% or less.
3. Must: "Purchase entry" link or post; add the S corp fixed-asset account first (F18). On Sold, link the deposit so it is not sales and note "preparer removes cost and records gain or loss".
4. Should: show disposal fields only under "Sold or removed"; "Status" not "Disposal"; in-use totals; selling expenses; register total against the asset account. "Export asset list". Hint: "Leave as Not set if your preparer has not told you."
### TD-040 Home office and reimbursements (redraw as two screens)
1. Must: "Home office" (sole proprietor inputs) and "Pay me back" (S corp or employees). No shareholder or self-reimbursement in sole proprietor books.
2. Must: show "Simplified method figure" beside actual cost ($750 against $1,680 on the sample); the preparer picks. Home costs typed here post no business expense.
3. Must: draw "Add expense", "Attach receipt" and "Mark as paid back". The claim is a liability; payback clears it and is never a second expense.
4. Must: a missing receipt warns and prints as "No receipt"; it never blocks. Copy: "1 item has no receipt: Phone, business part, Dec 9."
5. Should: "Submitted on" date with a 60-day flag; returned excess; approver line; every month's home share (Oct to Dec shows only October).
6. Should: ask "Regularly and only for business?" (daycare and storage exceptions); until answered, "Answer this to see the office share."; per-month area; mortgage interest, real estate tax, repairs, and office-only costs.
7. Should: "Your home office", "Save office details", "Reimbursement report", "An accountable plan is your business's rules for paying people back.", "Still owed $35.00" first, "Not yet" for "Not paid".
### TD-043 1099s received
1. Must: amounts by box (NEC 1a; MISC rents, royalties, other; K 1a; INT) and federal tax withheld, also totalled on TD-038.
2. Must: draw the "Link deposits" picker. For 1099-K, record fees, refunds, sales tax and personal amounts as reconciling lines. One deposit on two forms counts once in the $41,900.
3. Must: status with icon, color and "Off by $450.00". Copy: "Example Card Processor's 1099-K is $450.00 more than your books show. Check its deposits before changing anything. Forms can overlap." Button "Show deposits" on the row.
4. Should: "On 1099s (not interest)"; "Export comparison"; "Corrected form" tick; past years; "Not linked" status; difference note; "Books can be higher; books lower than forms needs a look." Tax ID warning above the fields.
### TD-055 Household books (redraw)
1. Must: drop the second expense form. Show household mode on the existing Expenses screen, with a real no-purpose rule (F15).
2. Must: add bank and debit payments that match imported lines, else they double (F16).
3. Must: remove the kind switch once entries exist, until TD-109 is fixed. First-time choice stays in setup, as "What are these books for?" (changes to setup are the owner's call).
4. Must: use real names: Healthcare, Gifts and Donations, Checking Account, Credit Card; "Paid from".
5. Should: add money in; drop the comparison table; keep received 1099s and estimated tax visible; say "no 1099 filing steps". On gifts of $250 or more: "Keep the charity's written receipt." Medical: "Reimbursed by insurance?"
### TD-094 Category rules and recurring entries
1. Must: recurring form gets "Paid from" and money in or out.
2. Must: "Review and post" shows editable date and both accounts, offers "Already in books" when a match exists, and matches later imports too. Handle past-due and locked years.
3. Must: "Move up", "Move down"; "Edit", "Stop repeating"; "Skipped Jan 1 rent. Undo"; confirm rule delete.
4. Should: two tabs with "Add a rule" and "Add a repeating entry"; "Learned from your last choice"; "Skip this time"; due entries first; day 29 to 31 defined; business checks (purpose, 1099 vendor) still run; say your rules beat the last-used suggestion.

## Disagreements and how they were settled
- **Missing receipt (sharpest).** CPA wanted the item excluded or marked "not substantiated". IRS said never block. F10 settles it: a $35 phone item can stand on its records, so warn and print. A company may still require receipts as its own policy.
- **TD-055, 2 to 2.** Code settles it (F15 to F17): the drawn form cannot save as shown. Redo.
- **TD-040, 3 to 1.** F9 and F8: one page mixes an employee reimbursement with a sole proprietor's home office. Redo.
- **TD-094, design alone for Redo; TD-039, CPA alone.** The fixes add fields and buttons to the same layout. OK with changes; 039 is the larger redraw.

## Flip threshold (OK to build)
The owner OKs a redrawn mockup showing the "Every screen" Musts 1 to 4, plus: 037 Musts 1-3; 038 1-4; 039 1-3; 040 two screens with 1-4; 043 1-3; 055 1-4; 094 1-3. Shoulds do not block.
**Not checked:** the Truth Finder did not rerun the design seat's 390 and 1280 layout test; nobody tested keyboard or screen reader. The "scan stays on this computer" copy needs a code check.

## Questions for a real CPA
1. Should the app suggest a quarter from the payment date, or only ask?
2. Is an S corporation officer's home cost best reimbursed under the plan, and which costs and records do you want?
3. Which fixed-asset fields do you need, and is per-year business use enough for listed property?
4. How should the owner's health insurance (more than 2%) and distributions out of proportion be recorded?
5. For a 1099-K, do you want reconciling lines in the app or only a note?

## Re-check after redraw (commit e84121a)
AI review. Read the pages and the 1280 px screenshots; 390 px, keyboard and screen reader were not checked.
**Musts: 23 done, 5 partly, 0 not done.** TD-040 and TD-055 are no longer Redo.

| Screen | Done | Partly, and the fix |
|---|---|---|
| Every screen 1-4 | 1, 2, 3, 4 | None. Edit states show only some fields. |
| TD-037 | 2, 3 | 1: no way to add a dated change for an existing owner; Edit looks like it overwrites. Add "Change ownership" with all owners on one date. |
| TD-038 | 3, 4 | 1: "A shareholder" never asks which one. Add a name list. 2: says the payment is "never an expense", including "The company". Limit that to an owner's tax and say what company tax posts to. |
| TD-039 | 1, 2, 3 | None. The S corp fixed-asset account is still a build task (F18). |
| TD-040 | 1, 2, 4 | 3: "New expense" has no category or liability account, so it cannot post. Sample entry uses Loans from Shareholders even for an employee. |
| TD-043 | 1, 2, 3 | None. |
| TD-055 | 1, 2, 3, 4 | None. "Debit or bank" is a new code value (F16). |
| TD-094 | 1, 3 | 2: says purpose and 1099 checks run, but "Review and post" has no purpose field. |

**New or misapplied tax claims**
1. TD-039 warning: the camera was bought in 2024 and is at 45% in 2026. A later-year drop is about recapture (paying back depreciation), not losing section 179 up front (/instructions/i4562, /instructions/i1040sc). Say "may have to report recapture. Ask your preparer." [High 2/2]
2. TD-038 "never an expense" is not in the Ledger and is too broad for a company's own tax. [Inferred]
3. Not in the Ledger: recovery period and convention choices (standard Form 4562 terms), "Extension payment counts toward no quarter" [Inferred], daycare or storage exception (checked in /publications/p587).

**Unclear for a busy user**
1. Add-forms are open by default, under an "Add" button that repeats them. Start them closed. Pay me back shows four blue buttons.
2. "Money posts once" plus an always-visible "Entry already in books" list: show the list only after that choice. Drop the question when nothing posts (personal account, overpayment).
3. TD-043: with "Choose one", all four form types' boxes show at once. Show none until a form is picked.
4. TD-037 "Wages paid" has no entry field or stated source. TD-038 "What Save does" is one dense block; show only the line that applies.
5. TD-039 shows a note for developers ("The chart has none today") in sole proprietor books.
6. The menu lists Shareholder register and Pay me back in sole proprietor books. The app should hide them by books type.

**Too long or cluttered (screenshots)**
1. Worst: TD-055, 3916 px. Each expense becomes a ten-line card even on a 1280 px desktop, about five screens for five items. Keep a table row there.
2. TD-043 (3374), TD-040 Pay me back (3130) and TD-039 (3045) stack list, link or add forms and states on one page. Closed forms fix most of it.
3. Row buttons wrap to two or three lines on TD-043, Pay me back and TD-094. Keep one button plus "Edit".
4. About a third of each page is "Screen states, shown for review". That is not part of the built screen.

**Before the OK:** fix the five "partly" rows, the camera warning and TD-055's card layout. The rest can be fixed during the build.

## Final vote and owner approval

- CPA, IRS rules and design seats: no Musts open at commit 4efa346.
- Bookkeeper: approved the two TD-039 fixes at commit 51b3dc1 (diff read only, nothing run).
- Owner: approved the mockups on 2026-12-28. No screen is built yet.
- Not tested: screen readers.
- For the TD-039 build: add the "Asset sale proceeds" balance-sheet account to the sole proprietor and S corporation charts.
