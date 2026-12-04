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

## Epics and features

Horizon drives the Roadmap page: `Now` (this release), `Next` (the CPA-ready release), `Later`.

| Epic | Horizon | Features |
|---|---|---|
| E1 Trust and release | Now | F1.1 Screens inside the exe · F1.2 One store, encrypted · F1.3 Trust claims proven · F1.4 Release and supply chain · F1.5 Offline by default |
| E2 Books and ledger | Next | F2.0 Double-entry core · F2.1 Reports screen · F2.2 Journal entries and reversals · F2.3 Accounts and registers · F2.4 Splits, transfers, opening balances · F2.5 Home that shows what needs you · F2.6 Posting fixes · F2.7 Setup and lock |
| E3 Year end, CPA ready | Next | F3.1 Close the year · F3.2 Carry balances forward · F3.3 CPA packet fixes · F3.4 Audit trail and retention |
| E4 Tax detail | Next | F4.1 S-corp owner pay and shareholders · F4.2 Charts and tax lines · F4.3 1099 rules · F4.4 Mileage and receipts · F4.5 Assets, home office, sales tax, inventory |
| E5 Papers and daily flow | Later | F5.1 Navigation and labels · F5.2 Faster sorting · F5.3 Household use · F5.4 Paper intake · F5.5 Statement import |
| E6 Quality and docs | Now | F6.1 Tests that match the product · F6.2 Docs that match main · F6.3 Agent workflows · F6.5 App foundations |
| E7 Scope decisions | Later | F7.1 Invoices and bills (owner decides) |
| E8 Privacy and vault | Now | F8.1 Masking · F8.2 Masking and vault hygiene · F8.3 Encrypted vault · F8.4 Backups and restore |

## Demo screens

The story map on the Demo page reads this table. Each row is one approved mockup in `docs/demo/`, in the order a user meets it. Tickets are the FT items that built the screen; the map pulls their epic and feature from the lines below, and shows open bugs and debt on those same features.

| Demo | Page | Screens | Tickets |
|---|---|---|---|
| D1 Release 1: the Windows app | demo/release1.html | Set up books · Lock them · Choose a folder · Privacy check · Sort and post · 1099 vendors | FT-014 · FT-017 · FT-012 · FT-016 · FT-007 · FT-011 · FT-008 · FT-009 · FT-018 · FT-019 |
| D2 Paper inbox and trips | demo/paper-intake.html | Add papers · What is it · Match the layout · Check and add · Trip logs and expense reports | FT-021 · FT-022 |
| D3 Release 2: proof and 1099s | demo/release2.html | Settings: network · Vendors: 1099 summary · Sort and post: vendor | FT-023 · FT-024 · FT-025 |
| D4 Backups and restore | demo/backups.html | Home reminder · Settings: backups · Restore: open, compare, done · Errors · New computer | FT-026 |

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
- [ ] FT-026 | Feature | E8 Privacy and vault | F8.4 Backups and restore | In progress | In flight | Sealed backups to any folder, safe restore, new-computer restore, guard for filed months (M8) | PR 79, fix round
- [x] FT-027 | Feature | E6 Quality and docs | F6.2 Docs that match main | Done | Shipped | Pages site: home, screen demos, one board for features, bugs and tech debt, roadmap | Pages site PR, Dec 4

## Bugs

Something that is broken today: the app does the wrong thing, or a screen says one thing and does another.

- [ ] BG-001 | Must | E1 Trust and release | F1.1 Screens inside the exe | Backlog | Architect | CI uploads only TrueBalance.exe, but the screens are loose wwwroot files beside it; a downloaded exe likely opens with no screens, and the CI self-test passes because it runs in the publish folder | .github/workflows/ci.yml:100-128; OfflineCPA/src/Desktop/Desktop.csproj:33 (inferred, not run) (was TD-001)
- [ ] BG-002 | Must | E1 Trust and release | F1.2 One store, encrypted | Backlog | Architect | Desktop mode still loads .env and honors ConnectionStrings:DefaultConnection, so a stray setting quietly switches the books to unencrypted Postgres | OfflineCPA/src/Backend/Hosting/BackendHost.cs:40,215-221 (was TD-002)
- [ ] BG-003 | Must | E1 Trust and release | F1.3 Trust claims proven | Backlog | Architect | desktop.log writes ex.Message without the PII masker, breaking the masked-logs claim | OfflineCPA/src/Desktop/AppLog.cs (was TD-004)
- [ ] BG-004 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Backlog | Bookkeeper | Transfers between own accounts and card payments post twice when both statements are imported, because duplicates are checked per account only | OfflineCPA/src/Application/Imports/ImportUseCases.cs:72-76 (was TD-008)
- [ ] BG-005 | Must | E2 Books and ledger | F2.6 Posting fixes | Backlog | Bookkeeper | The Expenses Purpose box has a value but no onChange, so typing does nothing and expenses that need a purpose can never post | OfflineCPA/frontend/src/features/expenses/ExpensesScreen.tsx:226-232 (was TD-011)
- [ ] BG-006 | Must | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | Known | A filed 1099 summary can change after filing (later-year reversal, link changes in locked periods, no generated date) | cpa-review-2026-12-03 item 3 (was TD-015)
- [ ] BG-007 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | Known | Tax-line summary shows meals at 100% vs line 24b at 50%, wrong total, ignores the year asked for | cpa-review-2026-12-03 item 6 (was TD-036)
- [ ] BG-008 | Should | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Backlog | Bookkeeper | With no balance column, the Ledger's Balance runs from zero, not the account's real balance | features/imports/SortScreen.tsx (was TD-028)
- [ ] BG-009 | Should | E3 Year end, CPA ready | F3.4 Audit trail and retention | Backlog | CPA | Expense changes and new trips write no audit row, and no screen shows the audit log | inferred (was TD-029)
- [ ] BG-010 | Should | E3 Year end, CPA ready | F3.4 Audit trail and retention | Backlog | CPA | Purge-originals deletes every year's originals at once, with no per-year purge and no check for linked receipts | vault/purge-originals (was TD-030)
- [ ] BG-011 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Esc anywhere jumps back a screen, even while typing, so a half-typed form is lost | shell/Shell.tsx:85 (was TD-047)
- [ ] BG-012 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Year pickers follow the computer clock, not the books' tax year | features/mileage; features/vendors (was TD-053)
- [ ] BG-013 | Could | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | The duplicate flag says "Same as the row above?" but means a match from an earlier import; posted expenses show "picked" | features/imports; features/expenses (was TD-070)
- [ ] BG-014 | Could | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | When the account list fails to load, the error is swallowed and the dropdown is just empty | features/expenses; features/papers (was TD-071)
- [ ] BG-015 | Should | E6 Quality and docs | F6.5 App foundations | Backlog | Architect | App theme text falls below 4.5:1 contrast: muted text on the page background 3.85:1, green on white 4.32:1, amber on white 4.16:1, status text on its tinted pill 3.7 to 4.45:1 | shared/theme.css (--muted, --ok, --warn, --accent on --bg, --surface and the soft tints)
- [ ] BG-016 | Should | E5 Papers and daily flow | F5.4 Paper intake | Backlog | Architect | Paper preview stays white in dark mode, so its light text is unreadable (1.18:1); file-type tags and the danger button use fixed colors, and white on the dark-mode red is 2.5:1 | features/papers/papers.css (.sheet, .ftag); features/templates/templates.css (.btn-danger)

## Tech debt

Missing screens, missing features, weak tests and stale docs: nothing is broken, but a user or CPA will hit it.

- [ ] TD-003 | Must | E1 Trust and release | F1.3 Trust claims proven | Backlog | Architect | Trust page says deleting the data folder and exe removes everything, but single-file self-extract unpacks native libraries under %TEMP% | docs/trust.md; Desktop.csproj IncludeNativeLibrariesForSelfExtract [Moderate 1/1, Microsoft docs]
- [ ] TD-005 | Must | E2 Books and ledger | F2.1 Reports screen | Backlog | CPA, Bookkeeper, Architect | No screen shows P&L, balance sheet, trial balance or GL, and no button builds the CPA packet; both exist only as API routes | frontend/src has no reports or cpa-packet call
- [ ] TD-006 | Must | E2 Books and ledger | F2.2 Journal entries and reversals | Backlog | CPA, Bookkeeper | No screen posts a manual or adjusting journal entry (depreciation, accruals, payroll, owner contributions, corrections) | ledger/entries API only
- [ ] TD-007 | Must | E2 Books and ledger | F2.2 Journal entries and reversals | Backlog | Bookkeeper | A posted mistake can't be reversed from the app, though the Ledger screen tells the user a correction adds a reversing entry | ledger/entries/{id}/reverse API only
- [ ] TD-009 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Backlog | CPA | No opening-balance step, so a business that switches mid-year starts cash, loans and equity at zero | inferred
- [ ] TD-010 | Must | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Backlog | CPA, Bookkeeper | An imported row or expense posts to one category only; loan payments, mixed receipts and payroll deposits can't be split | inferred
- [ ] TD-012 | Must | E4 Tax detail | F4.1 S-corp owner pay and shareholders | Backlog | CPA | No payroll records: no withholding or payroll-tax liability accounts, no gross-to-net, so owner pay gets booked net | inferred
- [ ] TD-013 | Must | E3 Year end, CPA ready | F3.1 Close the year | Backlog | Known | No way to close a year: no period created outside tests, no lock screen, lock state not shown | cpa-review-2026-12-03 item 1
- [ ] TD-014 | Must | E3 Year end, CPA ready | F3.2 Carry balances forward | Backlog | Known | Balance sheet and trial balance use one year only: no carry-forward, prior years' net income or opening column | cpa-review-2026-12-03 item 2
- [ ] TD-016 | Must | E4 Tax detail | F4.2 Charts and tax lines | Backlog | Known | Charts of accounts are incomplete and can't be extended (S-corp distributions, shareholder loans; Schedule C lines, credit card, fixed assets, owner draws; no Add account) | cpa-review-2026-12-03 item 4
- [ ] TD-018 | Should | E1 Trust and release | F1.3 Trust claims proven | Backlog | Architect | Does WebView2 reach Microsoft by default (reputation checks, runtime updates)? needs source; turn its services off or say so in the trust page | OfflineCPA/src/Desktop/MainForm.cs
- [ ] TD-019 | Should | E1 Trust and release | F1.3 Trust claims proven | Backlog | Architect | The socket sentinel returns early on Windows and the desktop app makes raw HttpClients outside the network gate | Infrastructure/Networking; Desktop
- [ ] TD-020 | Should | E1 Trust and release | F1.4 Release and supply chain | Backlog | Architect, Known | No version number, changelog, release workflow or checksum file; the exe is unsigned | Desktop.csproj; frontend package.json 0.0.0
- [ ] TD-021 | Should | E1 Trust and release | F1.4 Release and supply chain | Backlog | Architect | No NuGet lock files, Actions pinned by tag not SHA, signing password passed on the command line | .github/workflows/ci.yml
- [ ] TD-022 | Should | E1 Trust and release | F1.4 Release and supply chain | Backlog | Architect | Swashbuckle ships in the Release exe; a prerelease PdfPig parses untrusted PDFs; Dependabot backlog open | Backend.csproj; Infrastructure.csproj
- [ ] TD-023 | Should | E1 Trust and release | F1.2 One store, encrypted | Backlog | Architect | The Postgres prototype keeps its own migration set beside SQLite, so every schema change is written twice | Infrastructure/Migrations
- [ ] TD-024 | Should | E1 Trust and release | F1.3 Trust claims proven | Backlog | Architect | No crash handlers in the desktop app, so an error shows the default .NET dialog | OfflineCPA/src/Desktop/Program.cs
- [ ] TD-025 | Should | E2 Books and ledger | F2.3 Accounts and registers | Backlog | Bookkeeper | No screen lists accounts with balances or shows a register per account | inferred
- [ ] TD-026 | Should | E2 Books and ledger | F2.3 Accounts and registers | Backlog | Bookkeeper | Posted entries can't be searched or filtered by date, payee, amount or account | GET transactions has no screen
- [ ] TD-027 | Should | E2 Books and ledger | F2.5 Home that shows what needs you · F2.6 Posting fixes | Backlog | Bookkeeper | Home is a list of links with no first-run guide and no needs-attention counts | features/home/Home.tsx
- [ ] TD-031 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | CPA | A journal entry has no reference or source-document field; the GL export shows a GUID only | inferred
- [ ] TD-032 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | CPA | Reports run Jan 1 to Dec 31 only: no month or quarter ranges, no fiscal year | reports/{name}
- [ ] TD-033 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | CPA | Setup never asks cash or accrual basis and no report states it; do Schedule C line F and 1120-S Schedule B ask for it? needs source | features/setup
- [ ] TD-034 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | CPA | Nothing tracks book-to-tax differences or AAA; are Schedules M-1 and M-2 needed for this filer size? needs source | inferred
- [ ] TD-035 | Should | E3 Year end, CPA ready | F3.3 CPA packet fixes | Backlog | Known | CPA packet: README lacks periods and locks, no event-log CSV, GL lacks status and reversal columns, XLSX cells as text, receipts index, unreconciled warning on every account | cpa-review-2026-12-03 item 10
- [ ] TD-037 | Should | E4 Tax detail | F4.1 S-corp owner pay and shareholders | Backlog | CPA | No shareholder register (ownership percent, basis, distributions per shareholder) for K-1s | inferred
- [ ] TD-038 | Should | E4 Tax detail | F4.1 S-corp owner pay and shareholders | Backlog | CPA | Estimated tax payments can't be tagged with date, quarter and amount | inferred
- [ ] TD-039 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No fixed-asset register (placed in service, cost, business use, method, disposal) for Form 4562 | inferred
- [ ] TD-040 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No home office inputs and no accountable-plan reimbursement report | inferred
- [ ] TD-041 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No sales-tax payable account, so deposits that include sales tax inflate gross receipts | tax-maps
- [ ] TD-042 | Should | E4 Tax detail | F4.5 Assets, home office, sales tax, inventory | Backlog | CPA | No inventory account, so beginning and ending inventory for COGS can't be kept | tax-maps/1120s-2026.json
- [ ] TD-043 | Should | E4 Tax detail | F4.3 1099 rules | Backlog | CPA | No place to record 1099s the business receives (NEC, MISC, K, INT) or check them against gross receipts | features/papers
- [ ] TD-044 | Should | E4 Tax detail | F4.3 1099 rules | Backlog | Known | 1099 rules: entity type, attorney flag, payment kind; count expense or COGS debits only; exempt corporations except attorneys | cpa-review-2026-12-03 item 7
- [ ] TD-045 | Should | E4 Tax detail | F4.3 1099 rules | Backlog | Known | Vendor full tax ID is stored sealed but never opened (owner's call: drop it or add an audited reveal); no W-9 received date | cpa-review-2026-12-03 item 8
- [ ] TD-046 | Should | E4 Tax detail | F4.4 Mileage and receipts | Backlog | Known | Mileage: trip types, vehicle placed-in-service date, business miles by rate window (2026: 72.5 cents to Jun 30, 76 cents from Jul 1) | cpa-review-2026-12-03 item 9 [Moderate 1/1]
- [ ] TD-048 | Should | E5 Papers and daily flow | F5.2 Faster sorting | Backlog | Bookkeeper | Each row needs its own Post click; no post-all with suggested category or bulk category | features/imports/SortScreen.tsx
- [ ] TD-049 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Two step systems disagree ("Step 3 of 6" on screens vs 8 step pills in the shell) | shell/Shell.tsx; screens
- [ ] TD-050 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | The "Ledger" menu item opens a statement-sorting screen titled Sort and post | features/imports/route.tsx
- [ ] TD-051 | Should | E5 Papers and daily flow | F5.4 Paper intake | Backlog | Bookkeeper | The folder screen says it reads W-2s and W-9s, but the Paper inbox disables tax forms and no step takes them | features/intake; features/papers
- [ ] TD-052 | Should | E5 Papers and daily flow | F5.2 Faster sorting | Backlog | Bookkeeper | A batch shows only "CSV, staged", with no file name, account, dates or posted counts | features/imports/SortScreen.tsx
- [ ] TD-054 | Should | E5 Papers and daily flow | F5.2 Faster sorting | Backlog | Bookkeeper | "Business card" posts with no card account picked, so two cards can't be told apart | features/expenses
- [ ] TD-055 | Should | E5 Papers and daily flow | F5.3 Household use | Backlog | Bookkeeper | Household books are forced through business purpose and 1099 steps | features/expenses; shell
- [ ] TD-056 | Should | E5 Papers and daily flow | F5.1 Navigation and labels | Backlog | Bookkeeper | Raw code names on screens (SignedReversed, DebitCredit, trip-log) and a color-only stage bar | features/papers; features/templates
- [ ] TD-057 | Should | E6 Quality and docs | F6.1 Tests that match the product | Backlog | Architect | No end-to-end test drives the packaged exe through setup, unlock, import, post and export | inferred
- [ ] TD-058 | Should | E6 Quality and docs | F6.1 Tests that match the product | Backlog | Architect | Windows-only tests return early on Linux and pass; the Windows job checks a hard-coded floor of 473 tests | .github/workflows/ci.yml
- [ ] TD-059 | Should | E6 Quality and docs | F6.1 Tests that match the product | Backlog | Architect | Trust claims are still tagged Inferred and several point to a file, not a test | docs/trust.md
- [ ] TD-060 | Should | E6 Quality and docs | F6.1 Tests that match the product | Backlog | Architect | Home has no test, Templates one, Folder, Privacy and Mileage two; few test locked-books and server-error states | frontend tests
- [ ] TD-061 | Should | E6 Quality and docs | F6.1 Tests that match the product | Backlog | Architect | No accessibility testing (no axe, no keyboard or screen-reader checks) | frontend tests
- [ ] TD-062 | Should | E6 Quality and docs | F6.2 Docs that match main | Backlog | Architect | README says the Windows app is not merged and points to a 14-day PR artifact | README.md
- [ ] TD-063 | Should | E6 Quality and docs | F6.2 Docs that match main | Backlog | Architect | walkthrough.md describes the November Postgres prototype | OfflineCPA/walkthrough.md
- [ ] TD-064 | Should | E6 Quality and docs | F6.2 Docs that match main | Backlog | Architect | AGENTS.md repo state is frozen at Nov 25 (main 18db3df, PR 26) | AGENTS.md
- [x] TD-065 | Should | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | Feature board and product backlog still describe Nov 25; this file replaces them | docs/roadmap/feature-board.md; docs/backlog/product-backlog.md
- [ ] TD-077 | Should | E6 Quality and docs | F6.2 Docs that match main | Backlog | Architect | README calls TrueBalance open source, but the repo has no LICENSE file, so nobody may legally reuse the code | repo root, Dec 4
- [ ] TD-066 | Should | E6 Quality and docs | F6.3 Agent workflows | Backlog | Architect | .agent has no offline, crypto and double-entry pre-merge review, verification run, repo audit or lessons log | .agent/workflows
- [ ] TD-067 | Should | E8 Privacy and vault | F8.2 Masking and vault hygiene | Backlog | Known | The masker has no person-name detector, so names show unmasked app-wide | Later list
- [ ] TD-068 | Should | E8 Privacy and vault | F8.2 Masking and vault hygiene | Backlog | Known | Old plain files in processed/ are not cleaned; no data-key rotation | Later list
- [ ] TD-069 | Should | E2 Books and ledger | F2.4 Splits, transfers, opening balances | Backlog | Known | No reconciliation to a statement's ending balance (planned Release 3) | roadmap
- [ ] TD-072 | Could | E5 Papers and daily flow | F5.2 Faster sorting | Backlog | Bookkeeper | Auto-categorize is an invisible last-used-category rule; no rules screen, no recurring entries | inferred
- [ ] TD-073 | Could | E4 Tax detail | F4.4 Mileage and receipts | Backlog | CPA | Receipt kept is a yes or no with no warning for lodging or larger expenses; does Pub 463 set a receipt threshold? needs source | features/expenses
- [ ] TD-074 | Could | E6 Quality and docs | F6.2 Docs that match main | Backlog | Architect | Leftover prototype docs sit next to the code (architecture_research, implementation_plan, task, docs/roadmap) | OfflineCPA/*.md
- [ ] TD-075 | Could | E8 Privacy and vault | F8.2 Masking and vault hygiene | Backlog | Architect, Known | desktop.log has no size cap or rotation; ADDR fingerprint should use normalized text; README overstates masking | Desktop/AppLog.cs; Later list
- [ ] TD-076 | Could | E7 Scope decisions | F7.1 Invoices and bills (owner decides) | Backlog | CPA, Bookkeeper | No customers, invoices, bills or aging; council suggests saying in the docs that cash-basis books are the scope for now | inferred
- [x] TD-078 | Should | E6 Quality and docs | F6.2 Docs that match main | Done | Architect | Release 1 demo and the site shell used an old green theme and other fonts, so moving between screens changed color tones; all now use the app theme | docs/demo/release1.html; docs/index.html
