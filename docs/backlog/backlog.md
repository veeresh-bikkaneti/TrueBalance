# TrueBalance backlog: epics, features, bugs and tech debt

This file is the one source of truth for the whole product: shipped features, work in flight, bugs, and the tech debt the council found. The Pages site (Board, Feature map, Roadmap) reads it live. To check an item off, edit this file on GitHub: change `[ ]` to `[x]` and set the status to `Done`. To move a card, change its status.

Line format (one item per line, fields split by ` | `):
`- [ ] ID | Severity | Epic | Feature | Status | Seat | Gap | Evidence`

- Kind is in the ID: `FT-` is a feature (shipped or in flight), `BG-` is a bug (broken today), `TD-` is tech debt (missing or weak, not broken).
- Severity: `Feature` for FT items; for BG and TD items `Must` (wrong books, wrong tax output, data loss, PII leak, broken trust claim), `Should` (hit in a normal year), `Could` (polish).
- Status: `Backlog`, `Ready`, `In progress`, `In review`, `Done`. A checked box always counts as Done.
- Seat: for BG and TD items `CPA`, `Bookkeeper`, `Architect` or `Known` (raised in an earlier review); for FT items `Shipped` or `In flight`.
- Evidence: a file and line, a PR, or `inferred` (read from what the code lacks, not from a run).
- Source: council review of main `b2d9ce1`, Dec 4 2026 (three seats, clean context). IRS facts the council couldn't verify are written as questions marked `needs source`. Recordkeeping support only, not tax advice.

## Delivery plan (Dec 12)

The open items are sorted into four slices to a usable Windows MVP, then Release 3. `Plan:` at the end of each item's Evidence names its slice. Full plan: `docs/backlog/delivery-plan.md`.

| Slice | What it delivers | Items | Starts | Stops for Veeresh |
|---|---|---|---|---|
| S1 Release you can trust | Green Windows CI, exe that carries its screens, encrypted store only, masked logs, versioned release with checksums, docs that match main | BG-017, BG-001 to BG-003, TD-003, TD-018 to TD-022, TD-024, TD-057 to TD-059, TD-062 to TD-064, TD-074, TD-075, TD-077 | Wave A, now | License pick only (TD-077) |
| S2 Books you can trust | Journal entries and reversals, accounts and registers, opening balances, complete charts, splits, transfers posted once, purpose box, card account | TD-006, TD-007, TD-009, TD-010, TD-012, TD-016, TD-025, TD-026, TD-031, TD-054, BG-004, BG-005 | Wave A, now | Mockup `demo/ledger.html` |
| S3 Reports and year end | Reports and CPA packet on screen, close the year, carry balances, 1099 frozen after filing, meals at 50%, basis, audit rows | TD-005, TD-013, TD-014, TD-032, TD-033, TD-035, BG-006, BG-007, BG-009 | Wave A, now | Mockup `demo/reports.html` |
| S4 Daily flow | Post all, batch details, clear labels and steps, Home that shows what needs you, readable contrast, missing tests | BG-008, BG-011 to BG-016, TD-027, TD-048 to TD-051, TD-056, TD-060, TD-061 | Wave B, after S2 merges | Mockup `demo/home.html` |
| Rel3 Release 3 | Reconciliation, vault hygiene, per-year purge, name masking, 1099 and mileage rules, agent workflows | TD-069, TD-068, BG-010, TD-067, TD-044 to TD-046, TD-066, TD-023, TD-079 | After the MVP check on Windows | Tax ID choice (TD-045) |
| Later | Payroll detail beyond recording, assets, home office, sales tax, inventory, received 1099s, rules, invoices | TD-034, TD-037 to TD-043, TD-052, TD-055, TD-072, TD-073, TD-076 | After Release 3 | Scope calls |

Merge order: board PR, then S1, S2, S3, S4. Each merge needs Veeresh's yes that names the PR.

## Epics and features

Horizon drives the Roadmap page: `Now` (the Windows MVP, slices S1 to S4), `Next` (Release 3 and the CPA-ready tax detail), `Later`.

| Epic | Horizon | Features |
|---|---|---|
| E1 Trust and release | Now | F1.1 Screens inside the exe · F1.2 One store, encrypted · F1.3 Trust claims proven · F1.4 Release and supply chain · F1.5 Offline by default |
| E2 Books and ledger | Now | F2.0 Double-entry core · F2.1 Reports screen · F2.2 Journal entries and reversals · F2.3 Accounts and registers · F2.4 Splits, transfers, opening balances · F2.5 Home that shows what needs you · F2.6 Posting fixes · F2.7 Setup and lock |
| E3 Year end, CPA ready | Now | F3.1 Close the year · F3.2 Carry balances forward · F3.3 CPA packet fixes · F3.4 Audit trail and retention |
| E4 Tax detail | Next | F4.1 S-corp owner pay and shareholders · F4.2 Charts and tax lines · F4.3 1099 rules · F4.4 Mileage and receipts · F4.5 Assets, home office, sales tax, inventory |
| E5 Papers and daily flow | Now | F5.1 Navigation and labels · F5.2 Faster sorting · F5.3 Household use · F5.4 Paper intake · F5.5 Statement import |
| E6 Quality and docs | Now | F6.1 Tests that match the product · F6.2 Docs that match main · F6.3 Agent workflows · F6.5 App foundations |
| E7 Scope decisions | Later | F7.1 Invoices and bills (owner decides) |
| E8 Privacy and vault | Next | F8.1 Masking · F8.2 Masking and vault hygiene · F8.3 Encrypted vault · F8.4 Backups and restore |

## Demo screens

The story map on the Demo page reads this table. Each row is one approved mockup in `docs/demo/`, in the order a user meets it. Tickets are the FT items that built the screen; the map pulls their epic and feature from the lines below, and shows open bugs and debt on those same features.

| Demo | Page | Screens | Tickets |
|---|---|---|---|
| D1 Release 1: the Windows app | demo/release1.html | Set up books · Lock them · Choose a folder · Privacy check · Sort and post · 1099 vendors | FT-014 · FT-017 · FT-012 · FT-016 · FT-007 · FT-011 · FT-008 · FT-009 · FT-018 · FT-019 |
| D2 Paper inbox and trips | demo/paper-intake.html | Add papers · What is it · Match the layout · Check and add · Trip logs and expense reports | FT-021 · FT-022 |
| D3 Release 2: proof and 1099s | demo/release2.html | Settings: network · Vendors: 1099 summary · Sort and post: vendor | FT-023 · FT-024 · FT-025 |
| D4 Backups and restore | demo/backups.html | Home reminder · Settings: backups · Restore: open, compare, done · Errors · New computer | FT-026 |
| D5 Reports and year end | demo/reports.html | Reports · Pick a range · Close the year · Audit log | FT-030 |
| D6 Journal entries and accounts | demo/ledger.html | Accounts · Register · Journal entry · Reverse · Opening balances · Add account · Split a row · Matched transfer | FT-031 |

## Features (shipped and in flight)

- [x] FT-001 | Feature | E6 Quality and docs | F6.1 Tests that match the product | Done | Shipped | Baseline backend tests and CI gate | PR 13, Nov 24
- [x] FT-002 | Feature | E2 Books and ledger | F2.0 Double-entry core | Done | Shipped | Migrations and starter charts for household, Schedule C and 1120-S | PR 23, Nov 24
- [x] FT-003 | Feature | E2 Books and ledger | F2.0 Double-entry core | Done | Shipped | Double-entry ledger: balanced posting, locked posted entries, reversals, period lock | PR 28, Nov 25
- [x] FT-004 | Feature | E1 Trust and release | F1.3 Trust claims proven | Done | Shipped | Security hardening: loopback only, safe uploads, no secrets in code | PR 30, Nov 25
- [x] FT-005 | Feature | E6 Quality and docs | F6.2 Docs that match main | Done | Shipped | Code wiki agents read before the code | PR 31, Nov 26
- [x] FT-006 | Feature | E1 Trust and release | F1.5 Offline by default | Done | Shipped | Ports and adapters with a network-off gate, default deny | PR 44, Nov 26
- [x] FT-007 | Feature | E8 Privacy and vault | F8.1 Masking | Done | Shipped | PII masking core runs before statement import | PR 45, Nov 26
- [x] FT-008 | Feature | E5 Papers and daily flow | F5.5 Statement import | Done | Shipped | Staged statement import with review before posting | PR 46, Nov 27
- [x] FT-009 | Feature | E5 Papers and daily flow | F5.5 Statement import | Done | Shipped | Bank sign layout confirmed once; card balances read as owed; discard a wrong batch | PRs 47-49, Nov 27
- [x] FT-010 | Feature | E4 Tax detail | F4.2 Charts and tax lines | Done | Shipped | Versioned tax maps with tax line IDs on accounts | PR 50, Nov 27
- [x] FT-011 | Feature | E8 Privacy and vault | F8.1 Masking | Done | Shipped | Card, birth date, address, phone and email detectors; memos masked | PRs 51, 53, 54, Nov 27
- [x] FT-012 | Feature | E8 Privacy and vault | F8.3 Encrypted vault | Done | Shipped | Uploads encrypted at rest; wrapped data key; recovery code for a lost passphrase | PRs 52, 56, 61, Nov 27
- [x] FT-013 | Feature | E6 Quality and docs | F6.5 App foundations | Done | Shipped | App shell with self-registering feature folders, endpoint modules, tooling upgrade | PRs 55, 62, 64, Nov 27-30
- [x] FT-014 | Feature | E2 Books and ledger | F2.7 Setup and lock | Done | Shipped | Open TrueBalance safely and set up books (M1) | PR 67, Dec 2
- [x] FT-015 | Feature | E3 Year end, CPA ready | F3.3 CPA packet fixes | Done | Shipped | Ledger reports and the CPA packet export (API) | PR 70, Dec 2
- [x] FT-016 | Feature | E5 Papers and daily flow | F5.4 Paper intake | Done | Shipped | Bring in papers, privacy check, sort and post (M3) | PR 71, Dec 2
- [x] FT-017 | Feature | E2 Books and ledger | F2.7 Setup and lock | Done | Shipped | Lock your books with a passphrase (M2) | PR 73, Dec 2
- [x] FT-018 | Feature | E4 Tax detail | F4.3 1099 rules | Done | Shipped | 1099 vendors with sealed tax IDs (M2) | PR 73, Dec 2
- [x] FT-019 | Feature | E1 Trust and release | F1.4 Release and supply chain | Done | Shipped | One Windows app: TrueBalance.exe with the screens in WebView2 (M4) | PR 74, Dec 2
- [x] FT-020 | Feature | E3 Year end, CPA ready | F3.3 CPA packet fixes | Done | Shipped | CSV cells can't run as spreadsheet formulas | PR 75, Dec 2
- [x] FT-021 | Feature | E5 Papers and daily flow | F5.4 Paper intake | Done | Shipped | Paper inbox with templates for PDF, Word, web, text and CSV; modern app window (M5) | PR 76, Dec 2
- [x] FT-022 | Feature | E4 Tax detail | F4.4 Mileage and receipts | Done | Shipped | Trip logs, expense reports and receipts (M6) | PR 77, Dec 3
- [x] FT-023 | Feature | E1 Trust and release | F1.3 Trust claims proven | Done | Shipped | Network attempts list in Settings (M7) | PR 78, Dec 3
- [x] FT-024 | Feature | E4 Tax detail | F4.3 1099 rules | Done | Shipped | 1099 vendor summary with linked payments (M7) | PR 78, Dec 3
- [x] FT-025 | Feature | E2 Books and ledger | F2.6 Posting fixes | Done | Shipped | Ledger cleanups and vendor picker in Sort and post (M7) | PR 78, Dec 3
- [x] FT-026 | Feature | E8 Privacy and vault | F8.4 Backups and restore | Done | Shipped | Sealed backups to any folder, safe restore, new-computer restore, guard for filed months (M8) | PR 79
- [x] FT-027 | Feature | E6 Quality and docs | F6.2 Docs that match main | Done | Shipped | Pages site: home, screen demos, one board for features, bugs and tech debt, roadmap | Pages site PR, Dec 4
- [x] FT-028 | Feature | E6 Quality and docs | F6.2 Docs that match main | Done | Shipped | Delivery plan to the Windows MVP: four slices, merge order and fixed quality gates, with every open item tagged to its slice | PR 87, Dec 12
- [ ] FT-031 | Feature | E2 Books and ledger | F2.2 Journal entries and reversals | In review | Architect | Journal entry screen with reversals, registers and search, opening balances, posting on new books; review Musts and Add account open | PR 89

## Bugs

Something that is broken today: the app does the wrong thing, or a screen says one thing and does another.

- [x] BG-001 | Must | E1 Trust and release | F1.1 Screens inside the exe | Done | Architect | CI uploads only TrueBalance.exe, but the screens are loose wwwroot files beside it; a downloaded exe likely opens with no screens, and the CI self-test passes because it runs in the publish folder | .github/workflows/ci.yml:100-128; OfflineCPA/src/Desktop/Desktop.csproj:33 (inferred, not run) (was TD-001) · Plan: S1
- [x] BG-002 | Must | E1 Trust and release | F1.2 One store, encrypted | Done | Architect | Desktop mode still loads .env and honors ConnectionStrings:DefaultConnection, so a stray setting quietly switches the books to unencrypted Postgres | OfflineCPA/src/Backend/Hosting/BackendHost.cs:40,215-221 (was TD-002) · Plan: S1
- [x] BG-003 | Must | E1 Trust and release | F1.3 Trust claims proven | Done | Architect | desktop.log writes ex.Message without the PII masker, breaking the masked-logs claim | OfflineCPA/src/Desktop/AppLog.cs (was TD-004) · Plan: S1
- [ ] BG-004 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | In review | Bookkeeper | Transfers between own accounts and card payments post twice when both statements are imported, because duplicates are checked per account only; left: no Unmatch button or matched panel on screen | OfflineCPA/src/Application/Imports/ImportUseCases.cs:72-76 (was TD-008) · Plan: S2
- [x] BG-005 | Must | E2 Books and ledger | F2.6 Posting fixes | Done | Bookkeeper | The Expenses Purpose box has a value but no onChange, so typing does nothing and expenses that need a purpose can never post | OfflineCPA/frontend/src/features/expenses/ExpensesScreen.tsx:226-232 (was TD-011) · Plan: S2 · PR 89
- [x] BG-120 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Done | Bookkeeper | A negative opening balance loses its minus sign and posts on the wrong side | OfflineCPA/frontend/src/features/ledger/LedgerScreen.tsx:788 · Plan: S2 · PR 89
- [x] BG-121 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Done | Bookkeeper | Running opening balances again drops figures entered before | OfflineCPA/frontend/src/features/ledger/LedgerScreen.tsx:817 · Plan: S2 · PR 89
- [x] BG-122 | Should | E2 Books and ledger | F2.2 Journal entries and reversals | Done | Bookkeeper | Every manual entry gets the source-document text as its memo, so entries look alike | OfflineCPA/frontend/src/features/ledger/LedgerScreen.tsx:152 · Plan: S2 · PR 89
- [x] BG-123 | Must | E2 Books and ledger | F2.2 Journal entries and reversals | Done | CPA | The payroll template uses codes that are missing or belong to other accounts, and its sample figures are not labeled | OfflineCPA/frontend/src/features/ledger/format.ts:61 · Plan: S2 · PR 89
- [x] BG-124 | Must | E4 Tax detail | F4.2 Charts and tax lines | Done | CPA | Account 5630 and several Schedule L rows carry tax lines without a source that names them | tax-maps/1120s-2026.json:76 · Plan: S2 · PR 89
- [ ] BG-125 | Should | E4 Tax detail | F4.2 Charts and tax lines | Ready | CPA | Needs source: account 5630 (employer payroll taxes) has no Form 1120-S line, so it is mapped to none until a CPA or an IRS page names one | tax-maps/1120s-2026.json · PR 89
- [ ] BG-126 | Should | E2 Books and ledger | F2.2 Journal entries and reversals | Ready | CPA | S corporation books have no owner contribution or depreciation template: the chart has no accumulated depreciation account and the contribution account is a CPA choice | OfflineCPA/frontend/src/features/ledger/format.ts · PR 89
- [x] BG-006 | Must | E3 Year end, CPA ready | F3.3 CPA packet fixes | Done | Known | A filed 1099 summary can change after filing (later-year reversal, link changes in locked periods, no generated date) | cpa-review-2026-12-03 item 3 (was TD-015) (A payment counts in its own year when its reversal is dated later; vendor links in a locked period are refused; the summary carries its generated date (PR 90)) · Plan: S3
- [x] BG-007 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Done | Known | Tax-line summary shows meals at 100% vs line 24b at 50%, wrong total, ignores the year asked for | cpa-review-2026-12-03 item 6 (was TD-036) (Meals shown at the 50% share with the gross, tax map taken for the year asked for (PR 90)) · Plan: S3
- [ ] BG-008 | Should | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Backlog | Bookkeeper | With no balance column, the Ledger's Balance runs from zero, not the account's real balance | features/imports/SortScreen.tsx (was TD-028) · Plan: S4
- [x] BG-009 | Should | E3 Year end, CPA ready | F3.4 Audit trail and retention | Done | CPA | Expense changes and new trips write no audit row, and no screen shows the audit log | inferred (was TD-029) (Expense and trip changes write audit rows, shown in the Audit log tab (PR 90)) · Plan: S3
- [ ] BG-010 | Should | E3 Year end, CPA ready | F3.4 Audit trail and retention | Backlog | CPA | Purge-originals deletes every year's originals at once, with no per-year purge and no check for linked receipts | vault/purge-originals (was TD-030) · Plan: Rel3
- [ ] BG-011 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Esc anywhere jumps back a screen, even while typing, so a half-typed form is lost | shell/Shell.tsx:85 (was TD-047) · Plan: S4
- [ ] BG-012 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Year pickers follow the computer clock, not the books' tax year | features/mileage; features/vendors (was TD-053) · Plan: S4
- [ ] BG-013 | Could | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | The duplicate flag says "Same as the row above?" but means a match from an earlier import; posted expenses show "picked" | features/imports; features/expenses (was TD-070) · Plan: S4
- [ ] BG-014 | Could | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | When the account list fails to load, the error is swallowed and the dropdown is just empty | features/expenses; features/papers (was TD-071) · Plan: S4
- [ ] BG-015 | Should | E6 Quality and docs | F6.5 App foundations | Backlog | Architect | App theme text falls below 4.5:1 contrast: muted text on the page background 3.85:1, green on white 4.32:1, amber on white 4.16:1, status text on its tinted pill 3.7 to 4.45:1 | shared/theme.css (--muted, --ok, --warn, --accent on --bg, --surface and the soft tints) · Plan: S4
- [ ] BG-016 | Should | E5 Papers and daily flow | F5.4 Paper intake | Backlog | Architect | Paper preview stays white in dark mode, so its light text is unreadable (1.18:1); file-type tags and the danger button use fixed colors, and white on the dark-mode red is 2.5:1 | features/papers/papers.css (.sheet, .ftag); features/templates/templates.css (.btn-danger) · Plan: S4
- [x] BG-017 | Must | E6 Quality and docs | F6.1 Tests that match the product | Done | Architect | Windows CI is red on main: a backup restore test fails only some of the time ("Nothing was restored"), so the merge gate can't be trusted and a real restore may fail on Windows | CI windows job on b254ae3, Dec 4; the same test passed on the PR 79 head and on PRs 84 and 85 (tested Dec 12) · Plan: S1

## Tech debt

Missing screens, missing features, weak tests and stale docs: nothing is broken, but a user or CPA will hit it.

- [x] TD-003 | Must | E1 Trust and release | F1.3 Trust claims proven | Done | Architect | Trust page says deleting the data folder and exe removes everything, but single-file self-extract unpacks native libraries under %TEMP% | docs/trust.md; Desktop.csproj IncludeNativeLibrariesForSelfExtract [Moderate 1/1, Microsoft docs] · Plan: S1
- [x] TD-005 | Must | E2 Books and ledger | F2.1 Reports screen | Done | CPA, Bookkeeper, Architect | No screen shows P&L, balance sheet, trial balance or GL, and no button builds the CPA packet; both exist only as API routes | frontend/src has no reports or cpa-packet call (Reports screen with every report and a Build CPA packet button (PR 90)) · Plan: S3
- [ ] TD-006 | Must | E2 Books and ledger | F2.2 Journal entries and reversals | In review | CPA, Bookkeeper | No screen posts a manual or adjusting journal entry (depreciation, accruals, payroll, owner contributions, corrections); left: payroll, owner and depreciation templates use wrong accounts, no description field | ledger/entries API only · Plan: S2
- [x] TD-007 | Must | E2 Books and ledger | F2.2 Journal entries and reversals | Done | Bookkeeper | A posted mistake can't be reversed from the app, though the Ledger screen tells the user a correction adds a reversing entry | ledger/entries/{id}/reverse API only · Plan: S2 · PR 89
- [ ] TD-009 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | In review | CPA | No opening-balance step, so a business that switches mid-year starts cash, loans and equity at zero; left: negative balances lose their sign, a re-run drops earlier figures | inferred · Plan: S2
- [ ] TD-010 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | In review | CPA, Bookkeeper | An imported row or expense posts to one category only; loan payments, mixed receipts and payroll deposits can't be split; left: no split editor on screen, no expense splits | inferred · Plan: S2
- [ ] TD-012 | Must | E4 Tax detail | F4.1 S-corp owner pay and shareholders | In review | CPA | No payroll records: no withholding or payroll-tax liability accounts, no gross-to-net, so owner pay gets booked net; left: the payroll template does not post to the new accounts | inferred · Plan: S2
- [x] TD-013 | Must | E3 Year end, CPA ready | F3.1 Close the year | Done | Known | No way to close a year: no period created outside tests, no lock screen, lock state not shown | cpa-review-2026-12-03 item 1 (Close the year creates a period for each empty month, then locks all twelve; typed UNLOCK reopens one period (PR 90)) · Plan: S3
- [x] TD-014 | Must | E3 Year end, CPA ready | F3.2 Carry balances forward | Done | Known | Balance sheet and trial balance use one year only: no carry-forward, prior years' net income or opening column | cpa-review-2026-12-03 item 2 (Opening column, prior-year net income and retained earnings carry forward (PR 90)) · Plan: S3
- [ ] TD-016 | Must | E4 Tax detail | F4.2 Charts and tax lines | In review | Known | Charts of accounts are incomplete and can't be extended (S-corp distributions, shareholder loans; Schedule C lines, credit card, fixed assets, owner draws; no Add account); left: officer compensation account, unsourced tax lines | cpa-review-2026-12-03 item 4 · Plan: S2
- [x] TD-018 | Should | E1 Trust and release | F1.3 Trust claims proven | Done | Architect | Does WebView2 reach Microsoft by default (reputation checks, runtime updates)? needs source; turn its services off or say so in the trust page | OfflineCPA/src/Desktop/MainForm.cs · Plan: S1
- [x] TD-019 | Should | E1 Trust and release | F1.3 Trust claims proven | Done | Architect | The socket sentinel returns early on Windows and the desktop app makes raw HttpClients outside the network gate | Infrastructure/Networking; Desktop · Plan: S1
- [x] TD-020 | Should | E1 Trust and release | F1.4 Release and supply chain | Done | Architect, Known | No version number, changelog, release workflow or checksum file; the exe is unsigned | Desktop.csproj; frontend package.json 0.0.0 (the exe stays unsigned until a signing certificate is set; PR 88) · Plan: S1
- [x] TD-021 | Should | E1 Trust and release | F1.4 Release and supply chain | Done | Architect | No NuGet lock files, Actions pinned by tag not SHA, signing password passed on the command line | .github/workflows/ci.yml · Plan: S1
- [x] TD-022 | Should | E1 Trust and release | F1.4 Release and supply chain | Done | Architect | Swashbuckle ships in the Release exe; a prerelease PdfPig parses untrusted PDFs; Dependabot backlog open | Backend.csproj; Infrastructure.csproj (Dependabot backlog is tracked as TD-079; PR 88) · Plan: S1
- [ ] TD-023 | Should | E1 Trust and release | F1.2 One store, encrypted | Backlog | Architect | The Postgres prototype keeps its own migration set beside SQLite, so every schema change is written twice | Infrastructure/Migrations · Plan: Rel3
- [x] TD-024 | Should | E1 Trust and release | F1.3 Trust claims proven | Done | Architect | No crash handlers in the desktop app, so an error shows the default .NET dialog | OfflineCPA/src/Desktop/Program.cs · Plan: S1
- [ ] TD-025 | Should | E2 Books and ledger | F2.3 Accounts and registers | In review | Bookkeeper | No screen lists accounts with balances or shows a register per account; left: opening balance banner and screen tests | inferred · Plan: S2
- [ ] TD-026 | Should | E2 Books and ledger | F2.3 Accounts and registers | In review | Bookkeeper | Posted entries can't be searched or filtered by date, payee, amount or account; left: paging | GET transactions has no screen · Plan: S2
- [ ] TD-027 | Should | E2 Books and ledger | F2.5 Home that shows what needs you · F2.6 Posting fixes | Backlog | Bookkeeper | Home is a list of links with no first-run guide and no needs-attention counts | features/home/Home.tsx · Plan: S4
- [ ] TD-031 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | In review | CPA | A journal entry has no reference or source-document field; the GL export shows a GUID only; left: the GL export drops the entry id | inferred · Plan: S2
- [x] TD-032 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Done | CPA | Reports run Jan 1 to Dec 31 only: no month or quarter ranges, no fiscal year | reports/{name} (Month, quarter and custom ranges; the calendar year stays the only year (fiscal year was never built; owner can ask for it later) (PR 90)) · Plan: S3
- [x] TD-033 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Done | CPA | Setup never asks cash or accrual basis and no report states it; do Schedule C line F and 1120-S Schedule B ask for it? needs source | features/setup (Cash or accrual label saved with the books and stated on every report and the packet README (PR 90)) · Plan: S3
- [ ] TD-034 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | CPA | Nothing tracks book-to-tax differences or AAA; are Schedules M-1 and M-2 needed for this filer size? needs source | inferred · Plan: Later
- [x] TD-035 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Done | Known | CPA packet: README lacks periods and locks, no event-log CSV, GL lacks status and reversal columns, XLSX cells as text, receipts index, unreconciled warning on every account | cpa-review-2026-12-03 item 10 (README lists periods and locks; event-log report; GL status and reversal columns; date cells in XLSX; receipts index; one reconcile notice. Left for TD-080: posted-at column and receipts for entries that did not come from an expense (PR 90)) · Plan: S3
- [ ] TD-037 | Should | E4 Tax detail | F4.1 S-corp owner pay and shareholders | Backlog | CPA | No shareholder register (ownership percent, basis, distributions per shareholder) for K-1s | inferred · Plan: Later
- [ ] TD-038 | Should | E4 Tax detail | F4.1 S-corp owner pay and shareholders | Backlog | CPA | Estimated tax payments can't be tagged with date, quarter and amount | inferred · Plan: Later
- [ ] TD-039 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No fixed-asset register (placed in service, cost, business use, method, disposal) for Form 4562 | inferred · Plan: Later
- [ ] TD-040 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No home office inputs and no accountable-plan reimbursement report | inferred · Plan: Later
- [ ] TD-041 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No sales-tax payable account, so deposits that include sales tax inflate gross receipts | tax-maps · Plan: Later
- [ ] TD-042 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No inventory account, so beginning and ending inventory for COGS can't be kept | tax-maps/1120s-2026.json · Plan: Later
- [ ] TD-043 | Should | E4 Tax detail | F4.3 1099 rules | Backlog | CPA | No place to record 1099s the business receives (NEC, MISC, K, INT) or check them against gross receipts | features/papers · Plan: Later
- [ ] TD-044 | Should | E4 Tax detail | F4.3 1099 rules | Backlog | Known | 1099 rules: entity type, attorney flag, payment kind; count expense or COGS debits only; exempt corporations except attorneys | cpa-review-2026-12-03 item 7 · Plan: Rel3
- [ ] TD-045 | Should | E4 Tax detail | F4.3 1099 rules | Backlog | Known | Vendor full tax ID is stored sealed but never opened (owner's call: drop it or add an audited reveal); no W-9 received date | cpa-review-2026-12-03 item 8 · Plan: Rel3
- [ ] TD-046 | Should | E4 Tax detail | F4.4 Mileage and receipts | Backlog | Known | Mileage: trip types, vehicle placed-in-service date, business miles by rate window (2026: 72.5 cents to Jun 30, 76 cents from Jul 1) | cpa-review-2026-12-03 item 9 [Moderate 1/1] · Plan: Rel3
- [ ] TD-048 | Should | E5 Papers and daily flow | F5.2 Faster sorting | Backlog | Bookkeeper | Each row needs its own Post click; no post-all with suggested category or bulk category | features/imports/SortScreen.tsx · Plan: S4
- [ ] TD-049 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Two step systems disagree ("Step 3 of 6" on screens vs 8 step pills in the shell) | shell/Shell.tsx; screens · Plan: S4
- [ ] TD-050 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | The "Ledger" menu item opens a statement-sorting screen titled Sort and post | features/imports/route.tsx · Plan: S4
- [ ] TD-051 | Should | E5 Papers and daily flow | F5.4 Paper intake | Backlog | Bookkeeper | The folder screen says it reads W-2s and W-9s, but the Paper inbox disables tax forms and no step takes them | features/intake; features/papers · Plan: S4
- [ ] TD-052 | Should | E5 Papers and daily flow | F5.2 Faster sorting | Backlog | Bookkeeper | A batch shows only "CSV, staged", with no file name, account, dates or posted counts | features/imports/SortScreen.tsx · Plan: Later
- [x] TD-054 | Should | E5 Papers and daily flow | F5.2 Faster sorting | Done | Bookkeeper | "Business card" posts with no card account picked, so two cards can't be told apart | features/expenses · Plan: S2
- [ ] TD-055 | Should | E5 Papers and daily flow | F5.3 Household use | Backlog | Bookkeeper | Household books are forced through business purpose and 1099 steps | features/expenses; shell · Plan: Later
- [ ] TD-056 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Raw code names on screens (SignedReversed, DebitCredit, trip-log) and a color-only stage bar | features/papers; features/templates · Plan: S4
- [x] TD-057 | Should | E6 Quality and docs | F6.1 Tests that match the product | Done | Architect | No end-to-end test drives the packaged exe through setup, unlock, import, post and export | inferred · Plan: S1
- [x] TD-058 | Should | E6 Quality and docs | F6.1 Tests that match the product | Done | Architect | Windows-only tests return early on Linux and pass; the Windows job checks a hard-coded floor of 473 tests | .github/workflows/ci.yml · Plan: S1
- [x] TD-059 | Should | E6 Quality and docs | F6.1 Tests that match the product | Done | Architect | Trust claims are still tagged Inferred and several point to a file, not a test | docs/trust.md · Plan: S1
- [ ] TD-060 | Should | E6 Quality and docs | F6.1 Tests that match the product | Backlog | Architect | Home has no test, Templates one, Folder, Privacy and Mileage two; few test locked-books and server-error states | frontend tests · Plan: S4
- [ ] TD-061 | Should | E6 Quality and docs | F6.1 Tests that match the product | Backlog | Architect | No accessibility testing (no axe, no keyboard or screen-reader checks) | frontend tests · Plan: S4
- [x] TD-062 | Should | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | README says the Windows app is not merged and points to a 14-day PR artifact | README.md · Plan: S1
- [x] TD-063 | Should | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | walkthrough.md describes the November Postgres prototype | OfflineCPA/walkthrough.md · Plan: S1
- [x] TD-064 | Should | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | AGENTS.md repo state is frozen at Nov 25 (main 18db3df, PR 26) | AGENTS.md · Plan: S1
- [x] TD-065 | Should | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | Feature board and product backlog still describe Nov 25; this file replaces them | docs/archive/prototype/roadmap/feature-board.md; docs/backlog/product-backlog.md
- [ ] TD-077 | Should | E6 Quality and docs | F6.2 Docs that match main | Ready | Architect | README calls TrueBalance open source, but the repo has no LICENSE file, so nobody may legally reuse the code | repo root, Dec 4 · Plan: S1
- [ ] TD-066 | Should | E6 Quality and docs | F6.3 Agent workflows | Backlog | Architect | .agent has no offline, crypto and double-entry pre-merge review, verification run, repo audit or lessons log | .agent/workflows · Plan: Rel3
- [ ] TD-067 | Should | E8 Privacy and vault | F8.2 Masking and vault hygiene | Backlog | Known | The masker has no person-name detector, so names show unmasked app-wide | Later list · Plan: Rel3
- [ ] TD-068 | Should | E8 Privacy and vault | F8.2 Masking and vault hygiene | Backlog | Known | Old plain files in processed/ are not cleaned; no data-key rotation | Later list · Plan: Rel3
- [ ] TD-069 | Should | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Backlog | Known | No reconciliation to a statement's ending balance (planned Release 3) | roadmap · Plan: Rel3
- [ ] TD-072 | Could | E5 Papers and daily flow | F5.2 Faster sorting | Backlog | Bookkeeper | Auto-categorize is an invisible last-used-category rule; no rules screen, no recurring entries | inferred · Plan: Later
- [ ] TD-073 | Could | E4 Tax detail | F4.4 Mileage and receipts | Backlog | CPA | Receipt kept is a yes or no with no warning for lodging or larger expenses; does Pub 463 set a receipt threshold? needs source | features/expenses · Plan: Later
- [x] TD-074 | Could | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | Leftover prototype docs sit next to the code (architecture_research, implementation_plan, task, docs/roadmap) | OfflineCPA/*.md · Plan: S1
- [x] TD-075 | Could | E8 Privacy and vault | F8.2 Masking and vault hygiene | Done | Architect, Known | desktop.log has no size cap or rotation; ADDR fingerprint should use normalized text; README overstates masking | Desktop/AppLog.cs; Later list · Plan: S1
- [ ] TD-076 | Could | E7 Scope decisions | F7.1 Invoices and bills (owner decides) | Backlog | CPA, Bookkeeper | No customers, invoices, bills or aging; council suggests saying in the docs that cash-basis books are the scope for now | inferred · Plan: Later
- [x] TD-078 | Should | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | Release 1 demo and the site shell used an old green theme and other fonts, so moving between screens changed color tones; all now use the app theme | docs/demo/release1.html; docs/index.html
- [ ] TD-079 | Could | E6 Quality and docs | F6.5 App foundations | Ready | Architect | 19 open PRs hide real work: 15 from Dependabot (several majors failing CI, EF Core 9 waits for S7.1.2), stale prompt sync PR 84. Close PR 84, merge green patch bumps, close the majors and redo them in one tooling pass after Release 3, with the three wave A PRs as the only open work | GitHub API, Dec 12 [Tested] · Plan: Rel3
- [ ] TD-080 | Could | E3 Year end, CPA ready | F3.3 CPA packet fixes | Ready | CPA | General ledger has no posted-at column, and the receipts index lists only entries that came from an expense | cpa-review-2026-12-03 item 10 left over from TD-035; LedgerLine has no posted-at field · Plan: Rel3
