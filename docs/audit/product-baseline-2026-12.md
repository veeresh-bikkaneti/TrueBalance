# Product baseline, Dec 2026

Main `6d3cfa97fadd363ddba09ab3822abf7a6347bf71` (v1.2.5). This is an AI review, not a licensed professional's sign-off. Recordkeeping support, not tax advice.

**Windows: 295 of 306 launch rows done (96.4%). Android: 0 of 7. The audit added 69 rows.** [Tested: counted from the board]

Main moved to `04e7c20` (PR 221) after the audit. It is merged into this branch but was not audited. Its rows TD-160 to TD-162 are done and tagged Later, so the launch counts are unchanged; the whole board is 328 of 415.

## Waterfall picture
| Phase | Windows done / total | What blocks Windows | Android done / total | What blocks Android |
|---|---|---|---|---|
| Requirements | 66 of 66 listed, additions reviewed | nothing (owner made W-2, W-9, PDF statements Must) | 23 of 23 listed, additions reviewed | nothing |
| Design | 53 of 66 | lines with no ADR, plan or mockup | 20 of 23 | phone backup, export mockups |
| Build | 59 of 66 | TD-096, TD-097, TD-098, TD-181, TD-182, TD-183, BG-376, BG-377, BG-378, BG-379, BG-380 | 12 of 23 | only a spike, in open PR 218 |
| Test (cited) | 45 of 66 | backend not run here; exe needs Windows check | 6 of 23 | no device test |
| Release | 28 of 66 lines name a CHANGELOG version | CHANGELOG says Unreleased | 0 of 23 | nothing shipped |
| **Board launch rows** | **295 of 306** | TD-096, TD-097, TD-098, TD-181, TD-182, TD-183, BG-376, BG-377, BG-378, BG-379, BG-380 | **0 of 7** | TD-186, TD-187, TD-188, TD-190, TD-191, TD-192, TD-193 |

The last row is counted from the board. The phase rows count reader-written requirement lines and were not re-checked [Low 1/1].

## Council
Seats: CPA, bookkeeper, IRS rules, product owner, then a Truth Finder, three voters on requirements, three judges on gaps, and an architect seat on the splits. All cheaper models. 5 items voted Must and 11 Should. The verify, pstack and dyl-stack skills are not installed; their steps were done inline. The Truth Finder's check stands in for verify and wins over a seat's claim.

## Verify comparison
| Item | Requirement | Seats said | Truth Finder | Three votes | Result |
|---|---|---|---|---|---|
| M01 | Line-level Schedule C mapping for lines 8-27a and Part I, not only generic packet (REQ-105) | Must (CPA) | PARTLY | Should/Should/Drop | Should |
| M02 | Owner draws and contributions kept out of sole-prop expenses and gross receipts | Must (CPA, BK) | PARTLY | Must/Must/Drop | Must |
| M03 | 1099-K card reconciliation to gross receipts | Should (CPA) | PARTLY | Should/Should/Later | Should |
| M04 | Meals 50% deductible split on expense lines | Should (CPA) | PARTLY | Should/Should/Drop | Should |
| M05 | Depreciation/Section 179 at launch, not only later register | Should (CPA) | CONFIRMED | Should/Should/Later | Should |
| M06 | 1120-S 2% shareholder health insurance as W-2 box 1 wages | Should (CPA) | CONFIRMED | Should/Should/Later | Should |
| M07 | Household books: no Schedule C or 1120-S prompts; plain "not a tax return" statement on reports | Must (CPA) | PARTLY | Must/Must/Must | Must |
| M08 | Monthly period close refuses new or changed posts until reopened with logged reason | Must (BK) | PARTLY | Must/Must/Drop | Must |
| M09 | Reconciliation adjusting entry for a named difference | Should (BK) | CONFIRMED | Should/Should/Later | Should |
| M10 | Transaction detail export (GL or register CSV) for CPA handoff | Should (BK) | UNSUPPORTED | Drop/Drop/Drop | Drop |
| M11 | Month-end close checklist: unreconciled accounts and unposted Sort rows | Should (BK) | PARTLY | Should/Should/Later | Should |
| M12 | Recurring monthly entries saved as templates | Later (BK) | CONFIRMED | Later/Later/Later | Later |
| M13 | Retention period for business records (keep as long as tax law needs) | Must (IRS I1), Should (IRS I2) | CONFIRMED | Must/Must/Should | Must |
| M14 | Vehicle actual-expense records beyond mileage (REQ-032) | Should (IRS I3) | CONFIRMED | Should/Should/Later | Should |
| M15 | Business-use records for depreciated property | Later (IRS I4) | CONFIRMED | Later/Later/Later | Later |
| M16 | Employee expense and advance records | Later (IRS I5) | CONFIRMED | Later/Later/Later | Later |
| M17 | Balance assertion per account and date, fail loud | Should (PO) | CONFIRMED | Should/Should/Later | Should |
| M18 | Account open/close dates; block posting to closed accounts and deleting accounts with posted lines | Should (PO) | PARTLY | Should/Should/Later | Should |
| M19 | Attach source receipt or statement image to a posted entry | Should (PO) | PARTLY | Should/Should/Later | Should |
| M20 | Backup verify self-test: decrypt, schema check, zero-sum on restore | Must (PO) | CONFIRMED | Must/Must/Must | Must |
| M21 | Budget vs actual by category | Later (PO) | UNSUPPORTED | Later/Drop/Drop | Drop |
| M22 | DELETE REQ-019 static roadmap site on GitHub Pages | Later (PO) | CONFIRMED | Drop/Drop/Drop | Drop |
| M23 | DELETE REQ-020 optional Docker path | Later (PO) | CONFIRMED | Drop/Drop/Drop | Drop |
| M24 | DELETE REQ-052 payroll tax filings (941, W-3, unemployment) | Later (PO) | CONFIRMED | Drop/Drop/Drop | Drop |
| M25 | DELETE REQ-065 sales tax return by state | Later (PO) | CONFIRMED | Drop/Drop/Drop | Drop |

## New rows
| Row | Severity | Plan | Platform | Gap |
|---|---|---|---|---|
| BG-370 | Should | Later | windows | Purging a locked year warns with the IRS retention periods but does not block a year still inside them |
| BG-371 | Should | Later | windows | Restore checks the schema and shows totals, but no check seen that refuses a backup whose books do not sum to zero |
| TD-180 | Should | Later | windows | Owner draws and contributions are separate chart rows, but no test proves they stay out of sole-prop gross receipts and expense totals |
| BG-372 | Should | Later | windows | Reopens TD-108 (ticked Done): a user-added Meals account still counts 100%, and meals are not shown at 50% deductible on expense lines |
| TD-181 | Must | launch | windows | A W-2 cannot be taken as a paper: the kinds are statement, trip log, expense report and receipt only |
| BG-373 | Should | Later | windows | W-9 text masking is tested; no synthetic W-2 masking test was found |
| TD-182 | Must | launch | windows | A W-9 paper cannot be dropped and read, so its vendor name, last four tax-ID digits and date are not taken from it |
| BG-374 | Should | Later | windows | Image receipts (.png, .jpg, .jpeg) are allowed for upload, but no reader reads them into date, amount and vendor |
| TD-183 | Must | launch | windows | The PDF statement reader is marked experimental, so a text-layer PDF statement is not a supported import at launch |
| TD-184 | Should | Later | windows | Only axe runs on the main screens; no keyboard-only or screen-reader check exists, and the board's seven-screen count disagrees with the eight axe cases |
| BG-375 | Should | Later | windows | Older backups still hold full vendor tax IDs, which the release notes name as a stated limit |
| TD-185 | Could | Later | windows | Report screens say Not tax advice and the CPA packet says it is not a tax return; household screens do not say not a tax return |
| TD-186 | Must | launch | android | The Android shell boots the React screens, but the bridge covers only spike routes; lock, ledger accounts and balances, periods, entries and reports are not bridged |
| TD-187 | Must | launch | android | No parity test checks phone dispatcher routes against server routes, and ledger parity is not tested. Also: The phone masker has no test for a locked-books throw, and no test checks that Android errors and logs hold no raw PII |
| TD-188 | Must | launch | android | The PII fingerprint key is not wrapped with Android Keystore, and the books key is left raw between setup and vault seal. Also: The Android books file is encrypted only by a documented emulator step, and a wrong passphrase is refused only in docs |
| TD-189 | Should | Later | android | Phone paper import and share-in are not built: the upload route is not bridged and AndroidManifest.xml has no share intent filter |
| TD-190 | Should | launch | android | The phone has no Home route, no category picker on ledger rows, and no sort |
| TD-191 | Should | launch | android | Reports and CPA packet export and share are not bridged on the phone, and no approved mockup exists |
| TD-192 | Must | launch | android | No backup and restore round trip on the phone; the TD-156 row is missing and no mockup exists |
| TD-193 | Should | launch | android | No signed Android release plan or CI build of the APK, and the merged APK's INTERNET permission is not checked |
| TD-194 | Could | Later | android | No device test exists, there is no Android back handling in App.cs, and the 390px layout is unverified |
| TD-195 | Should | Later | windows | Schedule C line-level mapping covers lines 8 to 27a and Part I only partly; the generic packet is what the CPA sees for Part I |
| TD-196 | Should | Later | windows | Reconciliation refuses to finish unless the difference is 0.00 and offers no adjusting entry for a named difference. Also: No month-end close checklist: warnings exist for unposted rows and unreconciled accounts, but no checklist lists them together |
| TD-197 | Should | Later | windows | The actual-expense method has no record of vehicle actual costs, only mileage |
| TD-198 | Could | Later | windows | No balance assertion per account and date; the competitor research marks fail-loud assertions as adopted |
| TD-199 | Should | Later | windows | Accounts have no open or close date, so posting to a closed account is not blocked and an account with posted lines can be deleted |

Candidates rejected: C01, C02, C03, C13, C14 (C01 and C03 were settled not real by the architect seat, C13 and C14 by majority, C02 by the code check). Candidate ids are working ids.

## Owner decision, Dec 28
W-2, W-9 and PDF statement support are Must for Windows launch (TD-181, TD-182, TD-183). The judges had rated them Should.

| Row | Gap |
|---|---|
| BG-376 | Payroll has no year-end totals and no guided step to pay the withheld taxes; adds to TD-012 |
| BG-377 | No guided step pays collected sales tax to the state; adds to TD-041 |
| BG-378 | No guided flow for a bounced payment, refund, chargeback or customer deposit held |
| BG-379 | A net card deposit is not split into gross sales, processor fee and sales tax; covers TD-113 for launch |
| BG-380 | No guided split of a loan or card payment into principal and interest |

These five were added after the expert council and are Must, Windows launch.

## Ticked rows whose evidence failed
- **TD-108 only:** its own row text says a user-added Meals account still counts 100% (new BG row, Plan: Later). It is wrong tax output by the board's Must definition; the judges rated it Should.
- TD-006, BG-010, BG-004, BG-280, TD-010, TD-012 were questioned and hold on a second look. Some row texts still carry old "left:" notes.

## Where the code check overrode the votes
The votes made five Windows items Must. The audit lead then read the code. TD-006 reopening was dropped (templates post to 2210 to 2250, and entries have a description). Purge, restore, W-2 masking and the not-a-tax-return line were reworded and moved to Later, because the protection mostly exists.

## Limits
- CI on the merged head `95f1c3f` passed the `backend`, `windows`, `frontend`, `roadmap` and `wiki` jobs. That is main plus docs only, not the audited commit, and it does not prove any requirement line.
- Backend `dotnet test` did not run in the audit session (it did later, in CI, see below): build error CS0121 at `LicenseFilesTests.cs:19` on this Linux SDK. Frontend `vitest` 335 of 335 passed [Tested].
- Android judgments rest on PR 218 files and docs, not a device.
- Acceptance not fully met: Of five launch lines that had a gap note and no row, three now have rows (BG-387 to BG-389); one is TD-097 and one is a release-date note, not a product gap.
- The committed Roadmap table was stale on main (324 of 343; the rows say 325).
- Total token cap of 5M was passed; see the session report.

## Questions a real CPA should confirm before launch
1. How long must the app keep originals and books before a purge is allowed?
2. Should draws and contributions stay outside Schedule C receipts and expenses in every case the app supports?
3. Is payroll health insurance for a 2% S corporation shareholder needed at launch?
4. Are meals at 50% right for every meals line the app maps?
5. Which S corporation filers need Schedules L, M-1, M-2 and Form 1125-A from this app?


---

## Expert council gap review (second pass, Dec 28)

AI seats, not licensed CPAs, bookkeepers, IRS or legal advisers: CPA, bookkeeper, IRS rules, policy, money flow, then a Truth Finder and three voters. Question: what does the whole plan lack? Seats read every board row in condensed form. **The owner then added the five Must gaps to Windows launch as BG-376, BG-377, BG-378, BG-379, BG-380; the counts above include them.**

### The main finding
The books handle plain income and expenses. They do not guide money that moves in more than one step. Accounts mostly exist, so someone who knows double entry can post these by hand in the journal. Nothing walks a normal user through them.

| Gap | Council | Code check by the audit lead |
|---|---|---|
| G14 Loan and card payments split into principal and interest | Must 3/3 | Interest accounts exist; no schedule or guided split |
| G13 Card deposit split into sales, fee and sales tax | Must 3/3 | Fee account exists; TD-113 is Later |
| G12 Bounced payments, refunds, chargebacks, customer deposits | Must 3/3 | A returns account exists; no reversal or deposit flow |
| G08 Paying sales tax to the state | Must 3/3 | No remit step found on screen; payable account exists |
| G01 Payroll year-end totals and paying the payroll liabilities | Must 3/3 | Withholding posts; no totals or payment step found |
| G04 1099 lists | Must 3/3 | **Mostly built:** the issuing summary uses a per-year limit (2,000 dollars for 2026, docs/tax-facts.md). Matching received 1099s is TD-043 |

So five new Must gaps: G01, G08, G12, G13, G14, now rows BG-376, BG-377, BG-378, BG-379, BG-380.

### Scope: cash basis, no invoices or bills
Voters kept it, 3 of 3. The money-flow seat disagreed: contractors and businesses holding customer deposits cannot see who owes what.

### Split call
G03 (shareholder basis and K-1 detail) split Must, Should and Later. It turns on whether the app must produce K-1 figures or only hand records to a preparer. TD-037 already covers the register.

### Not required (policy seat, mostly [Inferred]; the FTC site was blocked)
FTC Safeguards program, IRS e-file provider duties, and privacy-law request handling, because the app is self-bookkeeping and sends nothing.

### All items
| Id | Function | Result | Votes | State | Evidence in repo | IRS evidence |
|---|---|---|---|---|---|---|
| G01 | Payroll year-end totals (W-2, 941/940) and payroll tax deposit/liability payment | Must | Must/Must/Must | PARTLY | PayrollRecords migration exists; withholding only (FL4: PayrollRecord.cs:82, PayrollEndpoints.cs:41, not re-run); TD-012 done gross-to-net only; no 941/940 or deposit hit | https://www.irs.gov/pub/irs-pdf/p583.pdf "Purchases, sales, payroll, and other transactions" (PDF, not checked) |
| G04 | 1099 issuing list with NEC/MISC threshold, and received 1099/1099-K match to gross receipts | Must | Must/Must/Must | PARTLY | 1099 vendor summary built (VendorEndpoints.cs:49); TD-044 done; received 1099s TD-043 Later; $2,000 threshold value not found in code (not re-run) | https://www.irs.gov/publications/p15 "payment threshold from $600 to $2,000" (OK); https://www.irs.gov/forms-pubs/about-form-1099-k "dollar limit reverts to $20,000" (OK) |
| G08 | Sales-tax remittance step and sales-tax period return report | Must | Must/Must/Must | PARTLY | SalesTaxPayable account exists (AccountKind.cs:22-23, TD-041 done); no payment step, no report | none |
| G12 | Refunds, chargebacks, bounced payments (returned-check reversal) and customer deposits held | Must | Must/Must/Must | MISSING | grep "bounce/NSF/returned check/nonsufficient" no bounce flow (BK1); chargeback grep 0 hits (FL2); VendorPayments.cs:357 only excludes refunds; first "refund" grep hits unrelated (ImportEndpoints.cs:15) | none |
| G13 | Card sale net deposit split (gross sales, processor fee, sales tax) | Must | Must/Must/Must | PLANNED-LATER | TD-113 Later; grep "net deposit/processor fee/merchant fee" 0 hits | none |
| G14 | Loan and card payment split into principal and interest, with amortization schedule | Must | Must/Must/Must | MISSING | BuildReport.cs:615-617 excludes principal (FL6); amortization grep no real hit; TD-010 done for splits only; TD-111 Later (S-corp card account) | none (interest-deduction treatment not fetched) |
| G02 | Owner pay vs distribution check (reasonable-compensation flag) | Should | Should/Should/Should | MISSING | grep "reasonable comp/officer pay" hits only LedgerScreen.tsx:965 help text; TD-101 Later | none (no IRS claim) |
| G05 | Fixed-asset register and depreciation (Form 4562, placed-in-service date, disposal) | Should | Should/Should/Should | MISSING | no fixed-asset entity; "depreciat" hits only AccountKind.cs:9 and reports; TD-039 Later | https://www.irs.gov/publications/p946 "Placed in Service" (OK) |
| G06 | Estimated tax payment log (date, quarter, amount) | Should | Should/Should/Should | PLANNED-LATER | grep "estimated tax" 0 hits; TD-038 Backlog, mockup approved per BK8 | none (IRS not fetched) |
| G07 | Home office inputs and accountable-plan reimbursement report | Should | Should/Should/Later | PLANNED-LATER | TD-040 Later; "home office" hits only BuildReport.cs:797 and a test string | https://www.irs.gov/publications/p587 "Exclusive Use" and "Exceptions to Exclusive Use" (OK) |
| G11 | Owner draw and contribution tracking, kept out of gross receipts | Should | Should/Should/Must | PARTLY | OwnerDraws and OwnerContributions accounts exist (AccountKind.cs:14-15); TD-180 Later: no test proves exclusion from gross receipts | none |
| G17 | Recurring entries and savings goals | Should | Should/Should/Later | PLANNED-LATER | TD-094 Backlog (recurring entries, rules); grep "recurring/savings goal" 0 hits; no savings-goal board row | none |
| G18 | Reconciliation adjusting entry for a named difference, and per-account balance assertions | Should | Must/Should/Should | PLANNED-LATER | ReconcileEndpoints.cs:64 "refused unless the difference is exactly 0.00"; TD-196 Later, TD-198 Later | none |
| G19 | Undo a posted import batch, and search posted entries | Should | Should/Should/Should | PARTLY | DiscardStagedBatch via ImportEndpoints.cs:72 covers staged rows only; no unpost hit; search exists (FT-031), paging left in TD-026 | none |
| G20 | Petty cash count and over/short account | Should | Should/Should/Should | MISSING | grep "petty/over.?short/cash count/cash drawer" 0 hits; no board row | none |
| G22 | Export all user data in open formats, outside the app | Should | Should/Should/Should | PARTLY | CPA packet and report exports exist (FT-015, BG-149); backup bundle FT-026; no full-data export row on board | none |
| G23 | One-step delete of everything including backups and leftover processed files | Should | Should/Should/Should | PARTLY | per-year purge (VaultEndpoints.cs:16, BG-010 done); LocalFileProcessorService.cs:122 removes plain staging file; TD-068 marked done yet POL3 cites processed/ leftovers | none |
| G24 | Retention periods with purge warning, and records-retention guidance including payroll 4-year note | Should | Should/Should/Should | PLANNED-LATER | BG-370 Later (warns but does not block); TD-105 marked done, footer text unverified; RollingFileLogger retention is logs only | https://www.irs.gov/publications/p583 "Kinds of Records To Keep" (OK), "Electronic records" (OK); retention table "3 years", "6 years", "Not limited" (OK); 4-year payroll wording not found |
| G25 | "Not tax advice, recordkeeping only" notice on household screens | Should | Should/Should/Should | PARTLY | exports carry it (VendorEndpoints.cs:63); TD-185 Could Backlog says household screens lack it | none |
| G26 | Keyboard-only and screen-reader checks on all screens | Should | Should/Should/Later | PLANNED-LATER | TD-184 Later; axe only (TD-061 done); test-a11y.ts exists (1006 bytes, content not read) | none |
| G28 | Receipt proof, adequate records, and scanned-copy storage controls | Should | Should/Should/Should | PARTLY | receipts built (FT-022, TD-073 done); no board row for scanned-copy controls; "scan/imag" grep noisy | https://www.irs.gov/publications/p463 "What Are Adequate Records?" (OK), "How To Prove Expenses" (OK); IRS10 irb97-22 not fetched |
| G03 | Shareholder register, stock/debt basis (Form 7203), K-1 and K-2/K-3 separately stated items | Split | Must/Should/Later | PLANNED-LATER | TD-037 Backlog, TD-112 Later, TD-110 Later; grep "shareholder/K-1/7203" hits only seed chart rows s-corporation.json:30,38 | https://www.irs.gov/forms-pubs/about-form-1120-s "code H, on Form 7203, S Corporation Shareholder Stock and Debt Basis Limitations" (OK); "The S corporation files a copy of this schedule with the IRS to report your share" (OK); K-2/K-3 page says "Expanded and new filing exceptions for Schedules K-2 and K-3 (Form 1120-S) beginning tax yea-" — "required from 2024" wording NOT found, IRS4 needs rewording |
| G09 | Household deduction summary by category | Later | Later/Later/Later | MISSING | grep "deduction summary" 0 hits; TD-055 Later | none |
| G10 | Form 1125-A COGS for S corp with inventory | Later | Later/Later/Later | PLANNED-LATER | TD-102 Later; Schedule C COGS exists (CostOfGoodsEndpoints.cs:9, TD-084 done) | none |
| G16 | Cash forecast and household budget versus actual | Later | Later/Later/Drop | MISSING | "forecast/budget" hits only weatherforecast and BookKinds.cs:10 label; TD-082 done is a cash-flow report, not a forecast | none |
| G15 | Unpaid bills and receivables tracking (not full AR/AP) | Drop | Later/Drop/Drop | MISSING | README.md:9 excludes bills and aging (FL10); TD-076 done as scope note; board F7.1 "Invoices and bills (owner decides)" Later | none |
| G21 | Written information security plan (maintainer and preparer documentation) | Drop | Drop/Drop/Drop | MISSING | grep "security plan" 0 hits; no board row | https://www.irs.gov/pub/irs-pdf/p4557.pdf "written information security plan" (local copy p4557.txt; PDF not curl-grepped) |
| G27 | Cash or accrual method recorded at setup | Drop | Drop/Drop/Drop | BUILT | BookEndpoints.cs:28-29 accepts cash or accrual only; TD-033 done; BG-175 done | https://www.irs.gov/publications/p583 "Choosing an Accounting Method" (OK) |

### Where each council item sits on the board
Must have counts toward launch. Good to have is Plan: Later.

| Item | Row | Tag |
|---|---|---|
| G01, G08, G12, G13, G14 | BG-376 to BG-380 | Must have |
| G02 | TD-101 | Good to have |
| G03 | TD-037, TD-110, TD-112 | Good to have |
| G04 | TD-043 (issuing list is built) | Good to have |
| G05, G06, G07 | TD-039, TD-038, TD-040 | Good to have |
| G09, G16 | BG-381 | Good to have |
| G10, G11 | TD-102, TD-180 | Good to have |
| G15 | BG-382 | Good to have |
| G17, G18 | TD-094, TD-196, TD-198 | Good to have |
| G19, G20 | BG-383, BG-384 | Good to have |
| G22, G23 | BG-385 | Good to have |
| G24, G25, G26 | BG and TD rows from the first pass (purge warning, household notice, keyboard check) | Good to have |
| G28 | BG-386 | Good to have |
| G21 | none: the rule binds paid preparers, not this app | not a gap |
| G27 | none: already built | not a gap |

Also left off because the claim did not hold: year-end carry-forward (reports roll earnings forward), transfers posted twice (a guard and test exist), and the code-signing decision (TD-092 is done). The new rows use BG ids because the reserved TD ids ran out; they are missing features, not all bugs. All reserved ids are now used.

---

## Entity types and modules (third council, Dec 28)

AI seats: individual and sole proprietor, partnership and LLC, S and C corporation, nonprofit, family money, product comparison, a product owner who merged and checked, and three voters. Not licensed advice. Claims about other products are from memory [Inferred] unless the repo research says so.

**Built for today:** household categories, sole proprietor and S corporation. No support for partnership, C corporation, nonprofit, trust, or an individual's Form 1040.

**Owner decision:** the voters made five tax-form items must-have (TD-300 to TD-302, TD-316, TD-319). The owner moved them to good to have.

**Offline limit:** Splitwise-style sharing can work on one computer or by passing files between people. Live shared balances and bank feeds need a network, which the app does not use.

**Ids:** these rows use TD-300 upward, outside the ranges in the audit brief, because TD-180 to 199 and BG-370 to 389 are full. No branch used an id above 199 in that series.

| Row | Module | Who | Tag | Gap |
|---|---|---|---|---|
| TD-300 | Entity | Individual (Form 1040) | Good to have | Wages, 1099-INT and 1099-DIV income and Schedule 1 adjustments (HSA, IRA, self-employed health insurance) have no line map, so these amounts cannot reach the return |
| TD-301 | Entity | Individual (Schedule A, Schedule B) | Good to have | There are no itemized categories (medical, state and local taxes, mortgage interest, gifts) and no payer list for interest or dividends |
| TD-302 | Entity | Individual (Schedule D, Form 8949) | Good to have | There is no sale ledger with cost basis, dates, proceeds and holding period, so capital gains cannot be built |
| TD-303 | Entity | Rental (Schedule E Part I) | Good to have | Rental income and expenses have no per-property chart or line map, so rent, repairs, insurance, mortgage interest and depreciation cannot be split by property |
| TD-304 | Entity | Rental (Schedule E report) | Good to have | There is no per-property report showing rents, expenses and net for each property beside the Schedule E total |
| TD-305 | Entity | Farm (Schedule F) | Good to have | There is no Schedule F chart or line map for farm income (livestock, produce) or farm expenses (feed, seed, fertilizer, veterinary) |
| TD-306 | Entity | Farm (livestock and feed records) | Good to have | There is no livestock count, feed purchase or crop inventory record for the year |
| TD-307 | Entity | Partnership (Form 1065) | Good to have | There is no Form 1065 chart or line map, and setup offers only household, sole-proprietor and S-corp kinds |
| TD-308 | Entity | Partnership (guaranteed payments, general-partner SE tag) | Good to have | There is no income or expense kind for guaranteed payments to partners, separate from owner draws, and no self-employment flag for general partners |
| TD-309 | Entity | C corporation (Form 1120 chart and Schedule L) | Good to have | There is no C-corporation chart, seed or 1120 line map; tax-maps/ has only 1120s-2026.json |
| TD-310 | Entity | C corporation (retained earnings and dividends) | Good to have | There is no retained-earnings roll-forward (beginning, net income, dividends, ending) and no dividends-paid account |
| TD-311 | Entity | Nonprofit (chart and net-asset classes) | Good to have | There is no nonprofit chart seed and no restricted or unrestricted class on accounts or entries |
| TD-312 | Entity | Nonprofit (donor and gift register) | Good to have | There is no donor or gift record, so no acknowledgment letter for gifts of $250 or more and no disclosure when a donor receives goods or services |
| TD-313 | Entity | Nonprofit (990 tier and functional expenses) | Good to have | There is no gross-receipts or total-assets test to pick 990-N, 990-EZ or 990, and no program, management and fundraising expense split |
| TD-314 | Entity | Trust or estate (Form 1041 chart and line map) | Good to have | There is no trust or estate kind, chart or 1041 map |
| TD-315 | Entity | Trust or estate (distributable net income and beneficiaries) | Good to have | There is no record of distributable net income or distributions per beneficiary, so accumulated income cannot be split from distributed income |
| TD-316 | Tax | Sole proprietor, single-member LLC (Schedule SE) | Good to have | There is no Schedule SE line, so net profit from Schedule C or F never becomes self-employment earnings |
| TD-317 | Tax | Multi-member LLC, partnership, corporation (Form 8832, Form 2553) | Good to have | There is no record of a tax-classification election (Form 8832) or S election (Form 2553) with its effective date |
| TD-318 | Tax | Nonprofit (Form 990-T) | Good to have | There is no unrelated business income by activity and no fiscal period for Form 990-T |
| TD-319 | Tax | Owner with several businesses (multiple Schedule C copies) | Good to have | One file cannot print a separate Schedule C copy for each business |
| TD-320 | Tax | Nonprofit 501(c)(3) (public support test) | Good to have | There is no public-support data for the Schedule A (Form 990) public charity test |
| TD-321 | Household | Household (bills calendar) | Good to have | There are no recurring bills with due dates and paid or unpaid status |
| TD-322 | Household | Household (savings goals) | Good to have | There is no goal with target amount, target date and progress |
| TD-323 | Household | Household (net worth by date) | Good to have | There is no asset and liability snapshot per date; TD-014 carry-forward is Done but gives one balance sheet at a time |
| TD-324 | Household | Household (debt payoff) | Good to have | There is no loan balance, rate, payment or payoff schedule |
| TD-325 | Shared | Household (shared expenses by person) | Good to have | There is no record of who paid each shared expense or how it splits between members |
| TD-326 | Shared | Household (settle up) | Good to have | There is no net amount one member owes another after shared expenses |
| TD-327 | Shared | Household (groups for trips and roommates) | Good to have | There is no named group that tags shared expenses |
| TD-328 | Books | Nonprofit (pledges and grants) | Good to have | There is no pledge or grant receivable and no release from restricted to unrestricted when money is spent |

Already covered by an existing row: There is no property record (address, placed-in-service date, cost, land share, personal-u (TD-039); There is no partner register with ownership percent, capital account (contributions, incom (TD-037); The C-corporation packet has no Schedule L by line and no yearly totals (TD-110); There is no monthly budget per category with rollover or unassigned amount; BG-381 asks on (BG-381); A member who does not own the book has no import of their shared expenses into the owner's (BG-385).
