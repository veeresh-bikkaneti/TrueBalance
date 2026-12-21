# Roadmap audit and real-world layout pack, December 2026

Branch `chore/roadmap-audit`, off main `08d5cfb` (v1.0.1). Read only: no product code changed,
no ticket row edited. Every verdict below is one of four words, and it carries the source that
proves it:

- **Still open** — the gap is real on main: a file and line, or a test, shows it.
- **Already done** — code or a passing test proves the row's gap is closed.
- **Stale** — a source or the code shows the row itself is wrong.
- **Can't tell** — a read of the code cannot settle it; the last column says what would.

Source tags: **[Tested]** a run I made in this branch; **[Inferred]** a read of the code, not a run;
**[High n/n]**, **[Moderate n/n]**, **[Low n/n]** for a tax fact, with the IRS page. A claim with no
source was deleted, not kept.

## 1. Counts

The board holds **167 checked Done rows and 51 open rows** on `08d5cfb`; two of the open rows still
carry the status `Done` (BG-172, BG-174), so the board page counts 169 shipped. This audit gives a verdict for
all 51 open rows, and re-checks 12 Done rows from Release 2 and v1.0.x by running the tests their
evidence names.

| Verdict | Open rows |
|---|---|
| Still open | 43 |
| Already done | 1 |
| Stale | 3 |
| Can't tell | 4 |
| **Total** | **51** |

The three stale rows are BG-172, BG-174 and TD-079. Two of them are the rows the board already
labelled "NOT A BUG" while leaving the box unchecked (BG-172, BG-174), and one describes a state of
the pull request list that no longer holds (TD-079: `gh pr list --state open` answers 0 today
[Tested]). The one already-done row is TD-052, which BG-192 closed in code.

## 2. Part A: verdict for every open row

### E1 Trust and release

| Ticket | Verdict | Proof |
|---|---|---|
| TD-023 | Still open | Two migration sets still ship: `OfflineCPA/src/Infrastructure/Migrations/` (SQLite, 20261124120000_InitialCreate.cs onwards) beside the Postgres prototype's own set; every schema change is written twice [Inferred]. |
| TD-089 | Can't tell | Round 10 read the file's first 16 bytes as all zeros. Nothing in the repo states the library's default cipher or its salt layout, so neither "expected" nor "fixed salt" is provable from code. **What would settle it:** one run that makes a fresh encrypted store, prints the first 16 bytes, then repeats with a different passphrase; and the library's documented default cipher page filed under `docs/research/verified-facts.md` [Inferred]. |

### E2 Books and ledger

| Ticket | Verdict | Proof |
|---|---|---|
| BG-133 | Still open | The register does not reload after a post: `OfflineCPA/frontend/src/features/ledger/LedgerScreen.tsx` has no refetch after the post handler (a search for a reload after posting finds none), and the reversal panel keeps its stale "Reason required" hint and its two "Reverse" buttons [Inferred]. |
| BG-163 | Still open | The polish cluster is unreported-but-real in code: no in-app dark-mode toggle, no Duplicate pill on a paper row, and "Add account" accepts any text for a tax line — none of the five named fixes is in `PapersScreen.tsx`, `SortScreen.tsx` or `LedgerScreen.tsx` [Inferred]. |
| BG-162 | Still open | The GL export still writes the entry GUID: `OfflineCPA/src/Application/Reports/BuildReport.cs:269` (`line.EntryId.ToString()`) and `:277` (the reversal's id) [Inferred]. |
| BG-176 | Still open | A board-only P2 row with no build instruction in its own evidence; no code change names it [Inferred]. |
| TD-069 | Still open | No reconciliation screen or route: a search of `OfflineCPA/src` finds reconciliation words only in report prose and models (`Application/Reports/BuildReport.cs`), never a use case or a route that matches a statement's ending balance. The import's balance check is a warning, not a reconcile [Inferred]. |
| TD-080 | Still open | `JournalEntry.PostedAtUtc` exists (`OfflineCPA/src/Domain/Entities/JournalEntry.cs:18`), but the general-ledger line the packet prints carries no posted-at field, and the receipts index still lists only expense-sourced entries [Inferred]. |
| TD-082 | Still open | No cash-flow report: a search of `OfflineCPA/src` for "cash flow" finds nothing, and `ReportKind` has no such member (`Application/Reports/BuildReport.cs:60`) [Inferred]. |

### E3 Year end, CPA ready

| Ticket | Verdict | Proof |
|---|---|---|
| BG-010 | Still open | `OfflineCPA/src/Application/Uploads/PurgeOriginals.cs:16-19` takes one boolean and purges every original at once; there is no year parameter and no check for a linked receipt. |
| TD-034 | Can't tell | Nothing tracks book-to-tax differences or AAA, so the build side is real. Whether Schedules M-1 and M-2 are needed at this filer size is a tax question, and the row itself says `needs source`. **What would settle it:** the 1120-S instructions page that names AAA and M-2, and a CPA note in `docs/tax-facts.md` [Inferred]. |

### E4 Tax detail

| Ticket | Verdict | Proof |
|---|---|---|
| BG-125 | Still open | `OfflineCPA/src/Infrastructure/Seed/s-corporation.json:35` still maps account 5630 to `1120S-NONE`. The row's own instruction is to wait for an IRS page or a CPA note that names the line; neither is in the repo [Inferred]. |
| BG-146 | Still open | A trip can be deleted (BG-197 shipped the control) but not edited: `frontend/src/features/mileage/MileageScreen.tsx` has no edit path, and validation messages still surface raw `.NET` text in the odometer pair path [Inferred]. |
| BG-172 | **Stale** | The row is marked `Done` and `` `- [ ]` ``, and its claim is checked out: `OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json:47` maps 6430 Employer Payroll Taxes to `SCHC-23`, which is IRS Schedule C line 23 ("Social security and Medicare taxes paid to match required withholding") — https://www.irs.gov/pub/irs-pdf/i1040sc.pdf [Moderate 1/1]. Close it. |
| BG-174 | **Stale** | The 2026 1099-NEC threshold the row disputes is already right where the code reads it: `tax-maps/years/2026.json:3` holds `"form1099Threshold": 2000` with the IRS source listed on line 5 — https://www.irs.gov/pub/irs-pdf/i1099mec.pdf [Moderate 1/1]. Close it. |
| TD-037 | Still open | No shareholder register: a search of `OfflineCPA/src` for shareholder, ownership or basis finds no entity [Inferred]. |
| TD-038 | Still open | No estimated-tax record: a search for estimated tax or quarterly payment finds no entity or route [Inferred]. |
| TD-039 | Still open | No fixed-asset register: no asset entity in `OfflineCPA/src/Domain/Entities/`, and the only Form 4562 words are in report prose [Inferred]. |
| TD-040 | Still open | No home-office inputs and no accountable-plan report: a search for home office finds one mention in report copy, no fields [Inferred]. |
| TD-041 | Still open | No sales-tax account or liability kind: a search of `OfflineCPA/src` for sales tax finds nothing [Inferred]. |
| TD-042 | Still open | There is an `AccountKind.Inventory` label used by the Schedule C left-out list, but no inventory account in any seed chart (`OfflineCPA/src/Infrastructure/Seed/*.json`), so beginning and ending inventory still have nowhere to go [Inferred]. |
| TD-043 | Still open | No place to record 1099s received: no entity or route [Inferred]. |
| TD-044 | Still open | 1099 rules are still one threshold: no entity type, no attorney flag, no payment kind; the word "attorney" appears nowhere in `OfflineCPA/src` [Inferred]. |
| TD-045 | Still open | The vendor's full tax ID is stored sealed and never opened; a search for a reveal path or a W-9 received date finds neither [Inferred]. |
| TD-046 | Still open | No rate window: `tax-maps/years/2026.json` holds only the 1099 threshold and no mileage rate, and the mileage report states it "never computes a deduction or a rate" (`Application/Reports/BuildReport.cs:849`). The rates themselves (72.5 cents to Jun 30, 76 cents from Jul 1) are the row's claim and are not in the repo: **needs source** — https://www.irs.gov/tax-professionals/standard-mileage-rates [Low 0/1 until filed]. |
| TD-083 | Still open | `Application/Reports/BuildReport.cs:849-850`: the mileage log is a record with no deduction and no rate, so it never reaches line 9; the Part IV vehicle questions are not asked anywhere [Inferred]. |
| TD-084 | Still open | The Schedule C map itself says so: `Application/Reports/BuildReport.cs:542` — "Part III detail is completed by your preparer for now (TD-084)" [Inferred]. |
| TD-085 | Still open | No cross-check between the 1099 vendor summary and line 11 accounts: `Application/Reports/BuildReport.cs:536` only asks the owner to compare with the forms received [Inferred]. |
| TD-086 | Still open | No "Check before your CPA" list: a search of `OfflineCPA/src` and `OfflineCPA/frontend/src` for that phrase or a check-before block finds nothing [Inferred]. |
| TD-073 | Can't tell | "Receipt kept" is still a yes or no with no threshold warning (`ExpenseReportKind.Fields` has the receipt field and no amount rule), so the build side is real. Whether Pub 463 sets a receipt threshold is a tax fact the row itself marks `needs source`. **What would settle it:** the Pub 463 page that names recordkeeping for travel, lodging and expenses, filed in `docs/tax-facts.md` — https://www.irs.gov/publications/p463 [Low until filed]. |
| TD-088 | Still open | No screen sets an account's kind: `LedgerScreen.tsx:128,173` is the books' *industry* kind, not a per-account kind, and no route writes `Account.Kind` [Inferred]. |

### E5 Papers and daily flow

| Ticket | Verdict | Proof |
|---|---|---|
| BG-129 | Still open | The setup Templates step still offers nothing: no template picker in `frontend/src/features/setup/SetupScreen.tsx` (a search for "templates" finds none there), so a new business walks past it with nothing saved [Inferred]. |
| BG-130 | Can't tell | TD-049 shipped one step list (`frontend/src/shared/StepEyebrow.tsx`), which may have closed part of this row. **What would settle it:** one setup-wizard run on the Windows exe, reading each step line and the app bar [Inferred]. |
| BG-131 | Still open | The paper card is still one button with colour-only stage segments; `PapersScreen.tsx` draws the card as a single clickable element with no per-stage control [Inferred]. |
| BG-147 | Still open | No in-app dark-mode toggle: a search of `frontend/src/features/settings/SettingsScreen.tsx` for "dark" finds nothing, and the three date paradigms are still in place [Inferred]. |
| BG-169 | Still open | A board-only P2 row: its own evidence says "don't build this round" [Inferred]. |
| BG-184 | Still open | Same: board-only P2 row, no build instruction [Inferred]. |
| BG-185 | Still open | Same: board-only P2 row, no build instruction [Inferred]. |
| BG-191 | Still open | Same: board-only P2 row, no build instruction [Inferred]. |
| BG-193 | Still open | Same: board-only P2 row, no build instruction [Inferred]. |
| BG-211 | Still open | A paper with no saved template loses its kind: `PapersScreen.tsx:183` seeds the kind from the suggestion, and `PapersScreen.tsx:480` only re-sets it from an enabled suggestion, so a paper reopened with no template shows an empty pick [Inferred]. |
| BG-212 | Still open | The batch caption is still the generic word: `frontend/src/features/imports/SortScreen.tsx:61` (`staged: 'ready to sort'`), and the paper list reads the same map [Inferred]. |
| TD-052 | **Already done** | BG-192 fixed this exact gap: `frontend/src/features/imports/SortScreen.tsx:499` prints `batch.sourceName`, and `BatchLabelRouteTests.Two_batches_carry_their_own_source_file_names` passes [Tested]. Close it, or reword it to whatever is left (dates and posted counts are still absent). |
| TD-055 | Still open | Household books still walk the business steps: the expense screen has no branch on the books' kind, and `household` appears in the frontend only in test fixtures [Inferred]. |
| TD-072 | Still open | No rules screen and no recurring entries: auto-categorize is still a last-used rule inside Sort, with no screen to see or change it [Inferred]. |

### E6 Quality and docs

| Ticket | Verdict | Proof |
|---|---|---|
| TD-066 | Still open | `.agent/workflows/` holds brainstorm, create, debug, enhance and orchestrate; there is no offline-review, crypto-review, double-entry-review, verification-run, repo-audit or lessons-log workflow, so four of the row's named gaps remain [Inferred]. |
| TD-077 | Still open | No `LICENSE` file at the repo root (`ls LICENSE*` finds none) [Tested]. Owner decision. |
| TD-079 | **Stale** | The row says 19 open pull requests hide real work. `gh pr list --state open --json number --jq length` answers **0** today [Tested]. Whatever is left of the Dependabot backlog is not visible on the pull request list; reword the row to name the dependency majors themselves, or close it. |

### E7 Scope decisions

| Ticket | Verdict | Proof |
|---|---|---|
| TD-076 | Still open | No customer, invoice, bill or aging entity in `OfflineCPA/src/Domain/Entities/` [Inferred]. |

### E8 Privacy and vault

| Ticket | Verdict | Proof |
|---|---|---|
| TD-067 | Still open | No person-name detector: a search of `OfflineCPA/src` for a name detector finds nothing under `Infrastructure/Pii/Detectors/` [Inferred]. |
| TD-068 | Still open | No data-key rotation (a search for rotation finds nothing), and old plain files under `processed/` are still not cleaned [Inferred]. |

## 3. Done rows re-checked by a run

These twelve rows are Done in Release 2 and v1.0.x, and their evidence names a test. I ran those
tests on this branch: **52 passed, 1 skipped, 0 failed** [Tested].

| Row | Test that proves it | Result |
|---|---|---|
| BG-134 | `WireEnumContractTests` | Passed [Tested] |
| BG-127 | `PaperPreviewRouteTests` | Passed [Tested] |
| BG-149 | `ExportRouteTests` | Passed [Tested] |
| BG-157 | `DateParserRouteTests` (one skip, the debit-column design conflict the row already records) | Passed, 1 skipped [Tested] |
| BG-159 | `CardBalanceRouteTests` | Passed [Tested] |
| BG-161 | `AuditNoGuidRouteTests` | Passed [Tested] |
| BG-188 | `RunningBalanceRouteTests` | Passed [Tested] |
| BG-195 | `ScheduleCTieOutSentenceRouteTests` | Passed [Tested] |
| BG-179, BG-186, BG-190 | `LeftOutAndAddOnceRouteTests` | Passed [Tested] |
| BG-136 | `ScheduleCMapTests` | Passed [Tested] |
| TD-087 | `StartingBalancesKindTests` | Passed [Tested] |

The frontend halves of these rows (PapersScreen, SortScreen, ReportsScreen) were not run here:
that needs `npm test` in `OfflineCPA/frontend`, which this audit did not run.

## 4. Roadmap claims in README and the wiki

| Claim | Verdict | Proof |
|---|---|---|
| "the app's own code makes no web calls" | **Holds, as worded** | README.md:3 and :7 say the *app's own* code, which is what BG-135 narrowed the claim to after the runtime's own connection was found. `NetworkSentinelTests` and the source scan are named there and pass in CI [Inferred]. The unconditional "no internet" wording is gone from the README; the wiki sheet still prints "No AI, no internet" (`wiki/entities/privacy-check.md:27`), and that one line is broader than what is proven — **reword it**. |
| "registers no AI assistant" | **Holds** | No model client, prompt or API key in `OfflineCPA/src`; every paper kind is a rule set (`Infrastructure/Papers/Kinds/*`), and `KindsModule.cs` registers rules only [Inferred]. |
| "personal details masked in the app's own log and error messages" | **Holds, narrower than "PII masked by default"** | The masker covers account, card, address, phone, email and birth-date patterns and runs before import; it has no person-name detector (TD-067, still open), so a name in a memo survives. The README's own wording is already the narrow one; a slogan that says "PII masked by default" would overstate it — **do not use it** [Inferred]. |
| "one command" install | **Holds** | README.md:35-44 gives `dotnet build OfflineCPA.sln -c Release` then the app; the release zip is one exe, and TD-081 recorded `--self-test` passing from a folder holding only the exe [Inferred from the recorded run]. |
| "a yearly packet a CPA can use" | **Holds for the packet, not for a finished return** | The packet, the Schedule C map and the exports exist and pass their tests (section 3). TD-080 (posted-at column, receipts index) and TD-082 (cash flow) are open, and the Schedule C map calls itself a draft with not-final lines 28/29 (`BuildReport.cs`), so "CPA ready" means "ready for your CPA to finish", which is what the README says [Inferred]. |

## 5. Tickets to close, tickets to reword, new gaps

**Close (four):** BG-172 and BG-174 (both already `Done`, box unchecked, claims disproved), TD-052
(closed by BG-192, proven by a passing test), TD-079 (0 open pull requests today).

**Reword (three):** BG-130 (say which step line disagrees after TD-049, or close it),
TD-052 (if anything remains, it is dates and posted counts, not the file name),
TD-079 (name the dependency majors instead of counting pull requests).

**New gaps found by this audit (six):**

| New | Severity | Gap | Proof |
|---|---|---|---|
| BG-213 | Should | A statement with a preamble above its header is read with no headers at all, so nothing can be mapped and the paper never gets past "Map the date column first". `CsvPaperReader.BuildTable` only tests row 0 for a header (`OfflineCPA/src/Infrastructure/Papers/Readers/CsvPaperReader.cs:88-100`). | Skipped test `A_statement_with_a_preamble_before_its_header_reads_its_columns` [Tested]. |
| BG-214 | Must | A PDF statement never maps: the reader builds a position table with **no header row** (`PdfPaperReader.cs:130`), and `FieldMapEntry.ResolveColumn` returns null unless the column index is inside the header count (`Application/Papers/PaperTemplateMap.cs:31-33`), so every PDF reaches "Map the date column first". | Passing test `A_text_layer_pdf_reads_its_table_but_carries_no_headers_for_the_guess` [Tested]. |
| BG-215 | Should | A trailing totals row becomes a record whose date cannot parse, so the whole statement fails at read instead of skipping one line (`StatementKind.BuildRecords` keeps any row with an amount; `StatementKind.Parse` throws "A row has no readable date"). | Skipped test `A_statement_with_a_trailing_totals_row_reads_only_its_lines` [Tested]. |
| BG-216 | Should | A saved template can be renamed or deleted but **not corrected**: `PUT /api/templates/{id}` takes a name only (`Backend/Endpoints/TemplateEndpoints.cs:31-41`). When a statement reads wrong after a saved map, the person must delete the template and map it again. | Skipped test `A_saved_template_can_be_corrected_when_a_statement_reads_wrong` [Tested]. |
| BG-217 | Should | The guesser matches whole words, so plural headers never match: "Withdrawals" and "Deposits" leave both amount columns for a person (`MapGuesser` word lists are singular, `Application/Papers/MapGuesser.cs:15-16`). | Passing test `The_guess_leaves_the_plural_withdrawal_and_deposit_headers_for_a_person` [Tested]. |
| BG-218 | Must | A statement with Debit and Credit columns and no Amount column cannot save a template at all: `SavePaperTemplate` refuses while any *needed* field resolves to no column (`Application/Papers/PaperUseCases.cs:328-331`), and the statement kind marks `amount` as needed (`Infrastructure/Papers/Kinds/StatementKind.cs:34-40`). The mapping itself is fine — the same fixture parses to -4.50 once a map is supplied. | Passing test `A_debit_and_credit_paper_cannot_save_a_template_because_the_amount_field_is_required` [Tested]. |

## 6. Part B: the real-world layout pack

Question: does paper intake read layouts it has never seen, without a standard template? The
answer comes from tests, not a code read: `OfflineCPA/tests/TrueBalance.Tests/Papers/RealWorldLayouts/RealWorldLayoutPackTests.cs`
runs the **real** readers (CSV, OFX, PDF), the **real** guesser (`MapGuesser` through `IPaperKind.GuessMap`),
and the **real** value parsers (`StatementKind.Parse`, `TripLogKind.Parse`, `ExpenseReportKind.Parse`)
over fixtures that are made up end to end — every name says FAKE and every figure is invented.
The fixtures are text constants in `Papers/RealWorldLayouts/Fixtures/LayoutFixtures.cs`: `.gitignore`
refuses `*.csv`, `*.ofx` and `*.qfx` so a statement file is never committed, and a fixture a reviewer
can read in the diff is worth more than a file. The three PDFs are built in the test from its own
`FakePdf` helper.

Run: **15 passed, 3 skipped (each skip names its new gap), 0 failed** [Tested].

| Layout | Format | Read | Auto-guessed fields | Fields a person fixed | Values right after confirm |
|---|---|---|---|---|---|
| bank-mmddyyyy-signed.csv | CSV | Yes | date, description, amount, balance | none | Yes: 2026-01-03, FAKE COFFEE CO, -4.50 |
| bank-posting-date-payee.csv | CSV | Yes | date (Posting Date), description (Payee), amount | none | Yes: -4.50 |
| bank-quoted-commas.csv | CSV | Yes | date, description, amount | none (a quoted comma stays inside the description) | Yes: "FAKE COFFEE CO, BRANCH 12", -4.50 |
| card-amount-unsigned-charges.csv | CSV | Yes | date, description, amount | amount layout (charges are unsigned, so the person picks the sign rule) | Yes: -31.10 |
| bank-transdate-memo-debit-credit.csv | CSV | Yes | date (Trans. Date), description (Memo), debit, credit | amount: the kind needs an Amount column, so the map cannot be saved (BG-218) | Yes, once a map is supplied: -4.50 |
| bank-debit-credit-details.csv | CSV | Yes | date, description (Details), balance | debit (Withdrawals) and credit (Deposits), both left by the guesser (BG-217) | Yes: -4.50 |
| bank-with-preamble.csv | CSV | Read, but with no headers | none | every field (BG-213) | No: nothing can be mapped |
| bank-trailing-totals.csv | CSV | Yes | date, description, amount | none, but the totals row breaks the read (BG-215) | No: the totals row has no readable date |
| statement.ofx | OFX | Yes | date, description, amount (fixed headers) | none | Yes: 2026-01-03, -4.50 |
| statement.qfx | OFX | Yes | date, description, amount (fixed headers) | none | Yes: 2026-01-11, -52.25 |
| PDF, date column first | PDF | Table read, no headers | none (a position table carries no header row) | every field (BG-214) | No: the map cannot resolve a column |
| PDF, description column first | PDF | Table read, no headers, column order follows the page | none | every field (BG-214) | No: same cause |
| Scanned PDF (image only) | PDF | No, by design | — | — | Stops with the fixed sentence: "This PDF is a scan. Reading scans comes later." |
| trip-log-date-destination-purpose-miles.csv | CSV | Yes | date, destination, purpose, miles | none | Yes: 2026-01-06, 12.4 miles |
| trip-log-odometer.csv | CSV | Yes | date (Trip Date), startingPoint, destination, purpose, odometerStart, odometerEnd | none | Yes: 12 miles from 41020 to 41032 |
| expense-report-date-paidto-amount-purpose.csv | CSV | Yes | date, paidTo, amount, purpose | none | Yes: 2026-01-04, 31.10 |
| expense-report-payee-purpose-date-paidwith.csv | CSV | Yes | paidTo (Payee), purpose, date, amount, paidWith | none (the columns are out of the usual order and still guessed) | Yes: 31.10, business card |

**Read with no field fixed by a person: 8** (five statements including both OFX/QFX, one trip log,
two expense reports). **Needed a person to fix a field: 3** (the card sign rule, the two plural
amount columns, and the debit/credit map that the save rule then refuses). **Failed: 5** (the
preamble, the trailing totals row, both text-layer PDFs, and the debit/credit save), plus the
scanned PDF, which fails on purpose with the fixed sentence.

Fingerprints hold the saved-template rule: a second statement in the same layout gives the same
fingerprint, so there is no new confirm; whitespace, case and digits in a header do not change it;
one renamed header, or one column fewer, gives a different fingerprint and a new confirm
[Tested].

### The paper column-fix flow, and whether a saved template can be corrected later

The check screen does offer a Column dropdown per field with a sample value, a Date style and an
Amount layout before "Save template and read" (`frontend/src/features/papers/PapersScreen.tsx`).
What it does **not** offer is a way back: `PUT /api/templates/{id}` takes a name and nothing else
(`Backend/Endpoints/TemplateEndpoints.cs:31-41`), the templates screen offers rename and delete
only (`frontend/src/features/templates/TemplatesScreen.tsx`), and `SavePaperTemplate` refuses a
field map that leaves a needed field unmapped (`Application/Papers/PaperUseCases.cs:328-331`). So a
statement read through a wrong saved map can only be fixed by deleting the template and mapping the
paper again — the delete-and-remap path exists, the correct-the-column path does not. That is
**BG-216**, a new gap, not a fix in this PR.

## 7. Part C: the roadmap on the board

`docs/backlog/backlog.md` now opens with a `## Roadmap` section: a Mermaid `flowchart LR` picture
under the heading, then one table of waves and chunks with each chunk's ticket ids and a
`done / total` count. `.agent/scripts/roadmap_counts.py` recomputes every count from the ticket
rows and rewrites the table in place, so the picture and the counts can be kept in step by running
one command. The board page in `docs/index.html` reads the same table and draws it on the Roadmap
view.

Tickets this audit moves inside the chunks (listed, not moved silently): BG-172 and BG-174 are
counted as done in Chunk 1 because their rows are `Done`; TD-052 and TD-079 are counted as open
until Veeresh approves closing them, so Chunk 1's count does not claim work this audit did not do.

Recordkeeping support only, not tax or legal advice.
