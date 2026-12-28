# X2 council: CPA, IRS rules checker, Truth Finder (2026-12-27)

**This is an AI review. It is not a licensed professional's sign-off, and not tax or legal advice.**

Scope: `.worktrees/x2-help` (9 help articles, SUPPORT.md) and `.worktrees/x2-android/docs/plans/x2/A-android.md`. Article paths below are short names under `OfflineCPA/frontend/src/features/help/content/`.

Tags: `n/n` = sources or code checks that support the finding, out of those consulted. IRS pages were read through a summarising fetch tool, so they are paraphrased here. Re-read the page before quoting it in the product.

IRS sources fetched 2026-12-27:
- [KEEP] https://www.irs.gov/businesses/small-businesses-self-employed/how-long-should-i-keep-records
- [583] https://www.irs.gov/publications/p583 (first 100k characters)
- [463] https://www.irs.gov/publications/p463 (recordkeeping chapter)
- [1099] https://www.irs.gov/instructions/i1099mec
- [SC] https://www.irs.gov/instructions/i1040sc, [334] https://www.irs.gov/publications/p334, [1120S] https://www.irs.gov/instructions/i1120s (all partial; no finding rests on 334 or 1120S)

## Must

| Row | Where | Finding and fix | Seat | Source | Tag |
|---|---|---|---|---|---|
| BG-354 | 02-your-daily-flow.md:13 | "Your original stays sealed in the vault" is not always true: Settings has a Purge that permanently deletes stored originals for a locked year, and no article mentions it. Fix: say originals stay until you purge them, and that purged files cannot be recovered. Check retention rules before purging or shredding paper (electronic storage has conditions). | CPA, IRS | code `src/Application/Uploads/PurgeOriginals.cs:21-40`; [583] | [High 2/2] |
| TD-154 | 03-year-end-and-cpa-packet.md:19-29 (with 08:17) | The checklist ends at "send the packet". The app keeps only the last four digits of a vendor tax ID, and the IRS copy of a 1099 may not use a truncated TIN. 1099-NEC is due January 31. Fix: add a step to get signed W-9s / full TINs to the preparer separately and securely, early enough for January 31. | CPA | [1099]; 08:17 | [High 2/2] |

## Should

| Row | Where | Finding and fix | Seat | Source | Tag |
|---|---|---|---|---|---|
| TD-155 | 03 (also 04, 05:25) | No help article says how long to keep records, although the app can purge originals and a lost passphrase loses the books. Fix: link the IRS page: generally 3 years, with 6-year, 7-year and indefinite cases, and at least 4 years for employment tax records. Advise keeping originals or exported reports somewhere that does not depend on the passphrase. | IRS | [KEEP], [583] | [High 2/2] |
| BG-355 | 03:7 | "Lines still waiting in the inbox stay unposted when you lock" merges two things. The close is refused while inbox papers are not imported, unless each is confirmed left out. Staged lines in Sort and post are only counted, stay unposted, and then sit in locked months. Fix: say both. | CPA | code `src/Application/Ledger/YearClose.cs:83-117` | [High 1/1] [Tested by reading code] |
| TD-156 | A-android.md:43, 58 | Android system backup is off and backup download is not bridged, so books created in this slice have no way out; uninstalling loses them. Fix: state "synthetic data only" for this slice and make backup/export a gate before real records. | IRS, CPA | plan lines; [583] (records must be preserved and reproducible) | [Moderate 2/2] [Inferred] |

## Could

| Row | Where | Finding and fix | Seat | Source | Tag |
|---|---|---|---|---|---|
| TD-157 | 02 | Mileage is never explained, though the packet includes a mileage log. Say: log each trip when it happens, with date, miles, destination, business purpose, and total miles for the year. | IRS | [463]; `CpaPacketExporter.cs:24` | [High 2/2] |
| TD-158 | 03:13, 23-29 | The year is closed before the preparer sees the packet; their adjustments then need reopening, one period at a time. Say so at lines 13-15. | CPA | code `YearClose.cs` (ReopenPeriod) | [Moderate 1/1] [Inferred] |
| TD-159 | 03:19 | The packet has the tax-line summary but not the Schedule C mapping report. Tell sole proprietors to export that one too. | CPA | `CpaPacketExporter.cs:16-30` | [High 1/1] |
| BG-356 | 03:8 | "Finish only shows up" conflicts with 02:37 ("stays off"). The button is shown but disabled. | Truth Finder | `ReconcileScreen.tsx:310` | [High 2/2] |
| BG-357 | A-android.md:73 | A $0.00 trial balance cannot catch a wrong account or swapped sides. Also assert per-account balances. | CPA | plan line 73 | [High 1/1] [Inferred] |

## Verdict and verify

| Item | Council verdict | Verify result |
|---|---|---|
| BG-354 purge vs "stays sealed" | Must | Confirmed in code and Pub 583 |
| TD-154 W-9 / 1099 January 31 | Must | Confirmed in 1099 instructions. Pub 334's table gives other IRS-copy dates, but its NEC footnote agrees on January 31 |
| TD-155 retention | Must | Downgraded to Should: the app already shows retention text in Purge and the Schedule C report |
| BG-355 year close wording | Must | Downgraded to Should: the app refuses with a message, so nothing is locked by surprise for papers |
| TD-156 Android backup | Must | Downgraded to Should: emulator-only slice |
| TD-157 mileage | Should | Downgraded to Could |
| TD-158, TD-159, BG-356, BG-357 | Could | Confirmed |
| 09:9 "no raw personal details" is absolute | Should | Dropped: masking behaviour was not fully traced, so nothing is shown to be false |
| State the 1099 dollar threshold in help | Could | Dropped: no article states one. (For reference, [1099] and [SC] give $2,000 for 2026; the app's data value was not checked) |
| S corporation officer pay, Schedule L / M-2, tax year | Should | Dropped: no article claims anything about them, and the fetched 1120-S text did not cover pay or tax year |
| SUPPORT.md, 01, 06, 07 | No tax or recordkeeping error | No finding |

No IRS or code contradiction was found in the "recordkeeping support only" statements.

## Questions for a real CPA

1. Is "originals may be purged after locking a year" acceptable, and what testing or procedures does electronic-only storage need before paper is destroyed?
2. Which retention period should the help suggest for a sole proprietor, and for an S corporation (including asset, basis and employment tax records)?
3. Should the year be closed before or after the preparer's adjusting entries?
4. For 1120-S: what does the preparer need that the 12-report packet does not hold (officer wages, shareholder distributions and basis, Schedule L / M-2 support)?
5. Is the packet without the Schedule C mapping report enough to prepare Schedule C?
6. How should full vendor TINs reach the preparer, given the app keeps only four digits?

## Second sitting (2026-12-27): PR 217 at 377bb04, PR 218 at b321dfd

**Still an AI review, not a licensed professional's sign-off.** A lean sitting: two seats in place of four (bookkeeper; CPA with the IRS check). The orchestrator checked the bookkeeper's findings 1 to 4 against the code, in place of a separate Truth Finder seat. The Help page's site code was not reviewed. BG-358, BG-359 and TD-151 to TD-153 are fixed on PR 217; the other rows are not.

| Row (proposed) | Item | Council verdict | Verify result | Seat | Fix | Tag |
|---|---|---|---|---|---|---|
| BG-358 | 02-your-daily-flow.md:25 sends receipts to Expenses but never says to Post them there | Must | Confirmed: `ExpensesScreen.tsx` has its own Post button and no article mentions it | Bookkeeper | Add the step here and in the 03 checklist | [High 1/1] |
| BG-359 | No article mentions opening balances (01, 02) | Must | Downgraded to Should: Home already asks for them (`Home.tsx:120`) | Bookkeeper | Add the step before the first posting | [High 1/1] |
| TD-151 | 02: reconcile also needs the statement ending balance and ticked cleared lines | Should | Confirmed in `ReconcileScreen.tsx` | Bookkeeper | Say both | [High 1/1] |
| TD-152 | 02: no way to correct a wrong posting is explained | Should | Confirmed: `LedgerScreen.tsx` offers Reverse | Bookkeeper | Say to reverse, then post again | [High 1/1] |
| TD-153 | 03:16: after reopening, nothing says to lock again and export a fresh packet | Should | Not separately checked | CPA | Add the sentence | [Moderate 1/1] [Inferred] |
| BG-343 | Android build does not tell its user "made-up data only" (ADR 0013) | Should | Not separately checked | CPA | Show a test-build banner | [Moderate 1/1] |
| none | 04: does not say how to undo a restore from the safety copy | Could | Not separately checked | Bookkeeper | Add one line | [Moderate 1/1] |
| none | maui-port.md: the real-data gate names backup but not the recovery code | Could | Not separately checked | Bookkeeper | Require both | [Inferred] |

The CPA seat found no Must. It confirmed the mileage lines against Publication 463, the retention periods against the IRS "How long should I keep records?" page, and the 1099-NEC date and full-TIN rule against the 1099 instructions and Publication 1099 [High].
