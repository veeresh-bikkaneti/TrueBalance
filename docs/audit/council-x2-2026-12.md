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
