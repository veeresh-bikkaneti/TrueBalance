# Product baseline, Dec 2026: PARTIAL, the audit stopped at its token cap

Head audited: `6d3cfa97fadd363ddba09ab3822abf7a6347bf71` (v1.2.5). This is an AI review, not a licensed professional's sign-off. Recordkeeping support, not tax advice.

**There is no fixed 100% yet.** No council, no votes, no verify pass, no new board rows and no Scope baseline section were done.

## Board today
- Windows launch rows: **295 of 298** done. Open: TD-096, TD-097, TD-098. [Tested: counted from the rows]
- Whole board: 325 of 343. Later rows: 30 of 45. [Tested]
- The committed Roadmap table still says 324 of 343; `roadmap_counts.py` rewrites it to 325. [Tested] This PR does not change the board.
- Android: **no board rows** (search: `android`, `maui` in `docs/backlog/backlog.md`). [Tested]

## Waterfall view (draft)
Read with care: the counts come from cheaper-model readers and were not re-checked. A filled cell means the reader named something, not that the phase is complete.

| Phase | Windows (launch REQ lines with an entry) | Android |
|---|---|---|
| Requirements | 52 written, not council-reviewed; ledger, reports, year end missing | 23 written, not council-reviewed |
| Design | 41 of 52 | 20 of 23 |
| Build | 46 of 52 | 12 of 23 |
| Test (cited, not all run) | 35 of 52 | 6 of 23 |
| Release (CHANGELOG) | 14 of 52 | 0 of 23 |

## Coverage
- Done: setup/trust/PII/backups/release, paper intake and sorting, vendors and tax areas, Android and open PRs.
- **Not traced: ledger and double entry, reconciliation, reports and CPA packet, year end and audit trail, code quality goal.**
- 89 requirement lines in `requirements-traceability-2026-12.md`. 60 launch lines carry a gap note.

## Tests run
- Frontend `vitest`: 335 of 335 passed. [Tested]
- Backend `dotnet test`: **did not run**. The build failed on this Linux box at `LicenseFilesTests.cs:19` with CS0121 (ambiguous `string.Split`). The cause may be the local SDK version; it was not checked. Needs CI or a Windows check.

## Ticked rows a reader says failed [Low 1/1, not re-checked, no votes]
- BG-280: ticked Done, but its own evidence says "Not reproduced in a test yet", "W8 ... not started" and "still to build" (docs/backlog/backlog.md:313) evidence: docs/backlog/backlog.md line 313; no test named for a plain-text receipt PDF
- TD-012: ticked Done but the Must is open: its own text says "left: the payroll template does not post to the new accounts" and wiki/entities/payroll.md:18 says no payroll screen is built evidence: docs/backlog/backlog.md:356, wiki/entities/payroll.md:18
- TD-006: ticked Done with "left: payroll, owner and depreciation templates use wrong accounts" in the row's own text evidence: docs/backlog/backlog.md:352 (BG-123, backlog.md:140, is also ticked on the same template)
- TD-010: ticked Done but the row says "left: no split editor on screen"; payroll deposits cannot be split evidence: docs/backlog/backlog.md:355

## Launch gap notes (candidate rows, not voted)
- REQ-001 (SETUP): One-command install: one command starts the app on 127.0.0.1 with no Docker or Postgres required Gap: no board row covers prompt 11; README.md:43 still says docker-compose starts Postgres. Searched: find for bootstrap, *install*.sh/ps1, Dockerfile; grep -i bootstrap in board, README, scripts.
- REQ-002 (SETUP): Setup wizard for a new business: templates step shows a control, and step buttons are keyboard-operable Gap: no keyboard test found for BG-210 in my search; "Needs Windows check" for focus order in WebView2.
- REQ-003 (TRUST): Public trust page matches the code: log masking, sealed keys, no back door for the books Gap: the cited test names were not all opened; release not proven.
- REQ-004 (PII): Stronger PII sanitization: names, account numbers and tax IDs are masked or tokenized before the log, errors and exports Gap: name masking is a heuristic with a precision and recall corpus, not a proof. W-2 and W-9 text is only "checked" (PrivacyEndpoints.cs:111, parse errors dropped); no W-2 or W-9 fixture test found. Searched: grep -i for W-2, W-9, SSN, EIN in src and tests.
- REQ-006 (ENCRYPTION): Books file is encrypted; a wrong passphrase fails closed; the recovery code resets the passphrase once Gap: TD-097 open: new migrations still written to both migration folders, against ADR 0012. DPAPI key protection needs a Windows check.
- REQ-007 (ENCRYPTION): Same encrypted store on Android Gap: no board row; Android encryption cannot be proven from main. Needs an Android check.
- REQ-008 (BACKUP): Sealed backups to any folder, safe restore, and restore on a new computer Gap: restore tests were flaky (BG-285 says fixed, 20 of 20 green on Dec 26); a real restore on the exe needs a Windows check. No backup route for Android or Docker.
- REQ-009 (HELP): Plain-words helper text on screens (account kind, reports, setup) Gap: no test found that checks the helper text itself.
- REQ-012 (ACCESSIBILITY): Automated accessibility checks (axe) run on the main screens Gap: board says seven screens; the file has eight cases. No screen-reader or keyboard-only test. Needs a Windows check with Narrator or NVDA.
- REQ-013 (ACCESSIBILITY): Input borders and text meet WCAG 3:1 non-text contrast in light and dark Gap: contrast checked in code only; visual check in the exe needs a Windows check.
- REQ-014 (LAYOUT): App stays usable at a small window size Gap: CI step result not opened; layout in the exe needs a Windows check.
- REQ-015 (RELEASE): Versioned release from a tag, with SHA256SUMS and per-file .sha256 files Gap: no release tag in the clone, so "shipped" is not proven. Owner must publish a release to close this.
- REQ-016 (RELEASE): Code signing: exe signed when a certificate is configured; unsigned until then Gap: no certificate, so the exe is unsigned; the signing path is untested. Owner decision needed on a certificate.
- REQ-017 (SUPPLY CHAIN): Locked dependency restore, so a swapped package fails the build Gap: the locked restore is checked by the workflow script, not by a unit test (trust.md says so).
- REQ-018 (SUPPLY CHAIN): No known-vulnerable npm packages at launch (axios, form-data, follow-redirects were flagged by the Nov 19 review) Gap: TD-098 open; PR 221 npm audit fix is in flight, not merged.
- REQ-022 (PAPER): Bring in an OFX or QFX bank file Gap: no board row or CHANGELOG line names OFX/QFX as shipped
- REQ-023 (PAPER): Read a PDF statement or receipt that has a text layer Gap: PDF is marked experimental (OfflineCPA/src/Application/Interfaces/IStatementImporter.cs:10-22)
- REQ-024 (PAPER): Read a scanned PDF or a photo of a paper (OCR) Gap: no OCR row exists; searched OfflineCPA/src for ocr, tesseract and "scan" and found only the refusal
- REQ-025 (PAPER): Accept image files (.png, .jpg, .jpeg) as a paper Gap: no board row for image receipts; searched Papers/Readers and PaperTemplateMap.cs:113-120 for png and jpg
- REQ-026 (PAPER): Read a Word (.docx) file Gap: BG-286 says Done but its evidence is "Do not guess" only; no test named
- REQ-029 (PAPER): Take a W-2 as a paper, mask its personal data, and route it to a kind Gap: no W-2 kind; kinds are StatementKind, TripLogKind, ExpenseReportKind and Receipt (OfflineCPA/src/Infrastructure/Papers/Kinds/KindsModule.cs:15-17); searched W-?2 in OfflineCPA/src, docs/privacy.md, docs/trust.md
- REQ-030 (PAPER): Take a W-9 and keep only the last four of the vendor tax ID and the W-9 date Gap: a W-9 paper cannot be dropped and read; W-9 received column is TD-100 (Plan: Later)
- REQ-034 (PAPER): An unsupported or unreadable file stops with a plain sentence and is not stored as a statement Gap: no test named for the sentence
- REQ-035 (SORT): Category-based input: pick a category per row in Sort and post, with the last-used category as the default Gap: no rules screen and no recurring entries; searched backlog for "rule" and "recurring"; OfflineCPA/frontend/src/shared/inboxRule.ts exists but no rule screen is found
- REQ-036 (SORT): Duplicate statement rows flagged on the same account (same date, amount, masked match key) Gap: identical rows inside one file are not flagged by design
- REQ-038 (SORT): Batch posting: Post all ready posts every ready row in one action Gap: no batch-level Post test in the backend found by name
- REQ-040 (SORT): Split a row across several categories, posted only when the lines equal the row total Gap: no split test found; searched SplitStagedRow in OfflineCPA/tests
- REQ-041 (SORT): Matched transfers between own accounts are labelled and posted once Gap: no test name checked
- REQ-045 (TAX AREAS): 1099-NEC issued: 2026 filing threshold of $2,000 Gap: threshold test name not found; I did not open the tax map
- REQ-049 (TAX AREAS): W-2, W-9 and 1099 tax forms taken at the papers step Gap: intake step exists in code; CHANGELOG has no version line for it
- REQ-050 (TAX AREAS): Payroll recording: gross pay, withholding lines and net must add up; one balanced entry posted to the named period Gap: TD-012 row says the payroll template does not post to the new accounts (backlog.md:356)
- REQ-051 (TAX AREAS): Payroll screen to enter payroll records Gap: owner must approve the mockup; searched "payroll" in OfflineCPA/frontend/src: only ledger files
- REQ-053 (TAX AREAS): S corp employer payroll taxes go to Form 1120-S line 12 (account 5630) Gap: CPA has not confirmed the mapping (CHANGELOG.md:40)
- REQ-054 (TAX AREAS): S corp officer pay account (5100, 1120-S line 7) and owner-pay recording Gap: owner pay is booked gross only once payroll screen exists (see TD-012)
- REQ-055 (TAX AREAS): S corp shareholder accounts: distributions (3300), loans to shareholders (1300), loans from shareholders (2400) Gap: no shareholder register, see next line
- REQ-060 (TAX AREAS): Household books: chart and templates for a household without business purpose or 1099 steps forced Gap: expenses still force business purpose and 1099 steps (TD-055 row, Plan: Later)
- REQ-061 (TAX AREAS): Cash or accrual basis asked at setup and stated on every report Gap: shipped version not located
- REQ-066 (ANDROID): Android app boots and shows the React screens on a phone Gap: React bundle not in app; no transport seam in shared/api.ts on branch; searched "shared/api" and "transport" on feat/maui-android, no hits for the seam
- REQ-067 (ANDROID): Books stored encrypted (SQLite3MC) in app-private storage Gap: header-not-plain-SQLite check exists only in docs/plans/maui-port.md emulator steps, not in a test; encrypted open on device not tested
- REQ-068 (ANDROID): Passphrase unlock: wrong passphrase refused, books routes refused while locked Gap: searched "wrong passphrase", "locked", "unlock" in DispatcherTests.cs and maui-port.md; emulator claim is doc-only
- REQ-069 (ANDROID): Vault route coverage: lock, and every ledger route the screens call Gap: lock route, ledger accounts/balances/periods/entries and reports not bridged; A-android slice 7 says 4-6 runs
- REQ-070 (ANDROID): Key handling: PII fingerprint key wrapped with Android Keystore (today stored raw in app-private storage) Gap: must land before any real data; no board row exists for it; searched "Keystore" and "fingerprint" in feat/maui-android
- REQ-071 (ANDROID): Books key not left raw between setup and vault seal (file truebalance.bookskey.machine) Gap: no fix and no test; no board row
- REQ-072 (ANDROID): Phone PII masking uses the same masker as the server, and fails safe while locked Gap: searched "Mask" and "IPiiMasker" in DispatcherTests.cs; no test for a locked-books mask throw
- REQ-073 (ANDROID): Paper import from phone: pick a statement or W-2/W-9 file with Android's picker Gap: upload route not bridged ("raw fetch calls for upload, papers" in A-android.md); no board row
- REQ-074 (ANDROID): Share a file from another app into TrueBalance (pdf, text, csv) Gap: no intent filter in AndroidManifest.xml; searched "intent" and "share" in feat/maui-android
- REQ-075 (ANDROID): Sorting and category input on phone (ledger by category, manual entry) Gap: no category picker, no sort; searched "category" in Mobile/ and mockups
- REQ-076 (ANDROID): Ledger: post entry and trial balance $0.00 off on phone Gap: real ledger use cases and parity with server not tested; ADR 0013 consequence says parity tests are required
- REQ-077 (ANDROID): Home screen on phone Gap: no Home route or screen on branch; searched "Home" in Mobile/
- REQ-078 (ANDROID): Reports and CPA packet export and share from phone Gap: export route not bridged; no mockup; no board row
- REQ-079 (ANDROID): Backup and restore: a backup made on the phone restores on a wiped phone and on Windows Gap: TD-156 row missing; no mockup (A-android slice 5 needs OKed mockup); searched "TD-156" on main and branch
- REQ-080 (ANDROID): No INTERNET permission in the release app; backups and cloud transfer excluded Gap: no CI step checks the merged APK; needs device or APK check
- REQ-081 (ANDROID): No open port or listening socket from the app Gap: needs device check; not in CI
- REQ-082 (ANDROID): Screens fit 390px phone width, touch, keyboard Gap: needs device check; A-android slice 9 needs an OKed mockup
- REQ-083 (ANDROID): Android back button behaviour Gap: no back handling in App.cs
- REQ-084 (ANDROID): Device test: app runs on a real Android phone, not only an emulator Gap: needs device check; no device test in repo
- REQ-085 (ANDROID): Signed release package and distribution (APK or store) with version tracking Gap: no release keystore plan, no install guide, no 16 KB page check; searched "keystore" and "install guide" on branch
- REQ-086 (ANDROID): Android CI build and bridge tests run in CI Gap: App APK not built in CI; ADR says manual; A-android says bridge tests run by hand, which contradicts PR 218 adding them to the test project
- REQ-087 (ANDROID): Dispatcher parity with server routes (status, JSON, error masking, throttle, restore refusal) Gap: no parity test, no throttle test; A-android slice 3 not started
- REQ-089 (ANDROID): Windows and Android ship on one date ("one date for both") Gap: estimate says Windows 1.2.4 ships, main CHANGELOG is 1.2.5 Unreleased; date is an inference, not a decision

## Open PRs, in flight
- PR 215: "docs(mockups): TD-096 batch row with account and posted count"; files docs/mockups/w12-td-096-batch-row.html, docs/mockups/w12.css; Windows-side mockup, no Android scope
- PR 216: "docs(mockups): X2 Android and help mockups"; covers Android back button, paper picker, share entry, help center desktop and phone, help link, support file, fonts
- PR 217: "docs(help): help articles, support guide and issue forms (X2, partial)"; help content 01-09, SupportEndpoints.cs, ErrorJournal.cs, SaveSupportFile.cs, SUPPORT.md; not Android code
- PR 218: "feat(mobile): Android spike with in-process bridge, ADR 0013 and port plan"; covers MAUI App, Bridge dispatcher, manifest, backup rules, global.json, ADR 0013, maui-port.md, A-android.md, DispatcherTests, wiki/entities/mobile-app.md
- PR 221: "fix: self-test files, negative journal lines and npm audit (v1.2.4 test findings)"; covers SelfTestRunner, SelfTestChecks, SelfTestCleanup, ledger negative lines in CreateDraftEntry.cs and LedgerScreen.tsx, npm package-lock; no Android code

## Questions for a real CPA before launch
Data not available: the CPA seat never ran.

## To finish
1. Trace the missing ledger, reports and year end area.
2. Council, Truth Finder, votes.
3. Gap rows from TD-180 to TD-199 and BG-370 to BG-389, then the Scope baseline section.
4. Raise the total cap or cut the method: five readers alone used about 5M, mostly cached reads.
