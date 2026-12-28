# Product baseline, Dec 2026

Main `6d3cfa97fadd363ddba09ab3822abf7a6347bf71` (v1.2.5). This is an AI review, not a licensed professional's sign-off. Recordkeeping support, not tax advice.

**Windows: 295 of 301 launch rows done (98.0%). Android: 0 of 7. The audit added 26 rows.** [Tested: counted from the board]

Main moved to `04e7c20` (PR 221) after the audit. It is merged into this branch but was not audited. Its rows TD-160 to TD-162 are done and tagged Later, so the launch counts are unchanged; the whole board is 328 of 372.

## Waterfall picture
| Phase | Windows done / total | What blocks Windows | Android done / total | What blocks Android |
|---|---|---|---|---|
| Requirements | 66 of 66 listed, additions reviewed | nothing (owner made W-2, W-9, PDF statements Must) | 23 of 23 listed, additions reviewed | nothing |
| Design | 53 of 66 | lines with no ADR, plan or mockup | 20 of 23 | phone backup, export mockups |
| Build | 59 of 66 | TD-096, TD-097, TD-098, TD-181, TD-182, TD-183 | 12 of 23 | only a spike, in open PR 218 |
| Test (cited) | 45 of 66 | backend not run here; exe needs Windows check | 6 of 23 | no device test |
| Release | 28 of 66 lines name a CHANGELOG version | CHANGELOG says Unreleased | 0 of 23 | nothing shipped |
| **Board launch rows** | **295 of 301** | TD-096, TD-097, TD-098, TD-181, TD-182, TD-183 | **0 of 7** | TD-186, TD-187, TD-188, TD-190, TD-191, TD-192, TD-193 |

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

## Ticked rows whose evidence failed
- **TD-108 only:** its own row text says a user-added Meals account still counts 100% (new BG row, Plan: Later). It is wrong tax output by the board's Must definition; the judges rated it Should.
- TD-006, BG-010, BG-004, BG-280, TD-010, TD-012 were questioned and hold on a second look. Some row texts still carry old "left:" notes.

## Where the code check overrode the votes
The votes made five Windows items Must. The audit lead then read the code. TD-006 reopening was dropped (templates post to 2210 to 2250, and entries have a description). Purge, restore, W-2 masking and the not-a-tax-return line were reworded and moved to Later, because the protection mostly exists.

## Limits
- CI on the merged head `95f1c3f` passed the `backend`, `windows`, `frontend`, `roadmap` and `wiki` jobs. That is main plus docs only, not the audited commit, and it does not prove any requirement line.
- Backend `dotnet test` did not run in the audit session (it did later, in CI, see below): build error CS0121 at `LicenseFilesTests.cs:19` on this Linux SDK. Frontend `vitest` 335 of 335 passed [Tested].
- Android judgments rest on PR 218 files and docs, not a device.
- Acceptance not fully met: 5 launch requirement lines carry a gap note with no board row (dropped as test-evidence only, duplicate or not a product gap, by one agent, not voted).
- The committed Roadmap table was stale on main (324 of 343; the rows say 325).
- Total token cap of 5M was passed; see the session report.

## Questions a real CPA should confirm before launch
1. How long must the app keep originals and books before a purge is allowed?
2. Should draws and contributions stay outside Schedule C receipts and expenses in every case the app supports?
3. Is payroll health insurance for a 2% S corporation shareholder needed at launch?
4. Are meals at 50% right for every meals line the app maps?
5. Which S corporation filers need Schedules L, M-1, M-2 and Form 1125-A from this app?
