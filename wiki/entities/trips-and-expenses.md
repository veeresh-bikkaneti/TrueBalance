---
checked:
  OfflineCPA/src/Infrastructure/Papers/Kinds/KindsModule.cs: 9141a9f124843da35deb33b263970372db0873c2
  OfflineCPA/src/Application/Papers/PaperUseCases.cs: 363064045fcd94c97691ac42d331075d72424dfb
  OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs: b22b719852a28d95c0e34d7ba7320be3e0bf687d
  OfflineCPA/src/Domain/Entities/MileageLogEntry.cs: 97d148d4f93b099d467665b3d642a719b59fdac8
  OfflineCPA/src/Infrastructure/Papers/Kinds/Expense/ExpenseReportKind.cs: 22f1045c0025e2530722d5cd072501d20d7428fc
  OfflineCPA/src/Application/Ledger/DiscardStagedBatch.cs: ca7a70a5865e541295f4a2fe47e2f458488a3fa5
  OfflineCPA/src/Application/Imports/TransferGuard.cs: 41f18adfb4bbd5de3bb44d4d10ef1b6467be26a9
  OfflineCPA/src/Application/Expenses/Expenses.cs: a95f9b55aeb5e3c453de326f53c5486d32bade7c
  OfflineCPA/src/Application/Expenses/ExpenseMatcher.cs: 943d147715b2bccf3d8c58c7351824a2fd040bd0
  OfflineCPA/src/Domain/Entities/ExpenseRecord.cs: 1b8feafc5b9b5da903c898d8cd13a97e0a82f9e4
  OfflineCPA/frontend/src/features/papers/PapersScreen.tsx: 41f04fe5c0dbde28b0d15e660a52ab052c3676e3
  OfflineCPA/src/Application/Reports/BuildReport.cs: 63fbf0db7bfa682f2ec6326eda174cfd74c95c3b
  OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs: d073752fbe0897640f370f91284d33450050e1c2
  OfflineCPA/src/Application/Mileage/MileageLog.cs: 12bfffd519dcfe3a5cd75afd10cc093deaa00bfb
  OfflineCPA/src/Application/Mileage/TripYearGuard.cs: 63e7f7ab1aa504566c2942dcbeca66a742ddf1d3
  OfflineCPA/src/Infrastructure/Papers/Kinds/Trip/TripDestination.cs: 5e79a152ce0460d1f78bfd091f859d3c577495d3
  OfflineCPA/tests/TrueBalance.Tests/Papers/MileageYearTests.cs: db69fffb3aaa2c4e9db9fd90bebd57e638c21a30
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 8f5fd711f9528067bdb360f9b5b6b02150b5d0ed
  OfflineCPA/frontend/src/features/expenses/ExpensesScreen.tsx: 7d70898393be2cf4cfc7a67d9050c85f9c551dc9
  OfflineCPA/src/Application/Ledger/PostSplitEntry.cs: 71ce4dcedebf06f4205110dde552fa65f74f824c
  OfflineCPA/frontend/src/shared/splits.ts: fa11841cde4477a291c3f958eaf7a9e7ef81f74c
  OfflineCPA/frontend/src/features/mileage/MileageScreen.tsx: 771b8f8ae6dec7d292a57afb2dbb8e0a8e3c4574
  OfflineCPA/src/Application/Ledger/ExpenseTripAudit.cs: c281b52745cb54a02760a7243f5611686e0b940f
  OfflineCPA/frontend/src/features/mileage/MileageScreen.test.tsx: 2389b8b7690f26b6bcb92d74aae410c9f8753256
  OfflineCPA/tests/TrueBalance.Tests/Papers/RealWorldLayouts/RealWorldLayoutPackTests.cs: 258794c4ec5cf802c1853d031480f4f62de52a46
---

# Trips and expenses (slice M6)

Trip logs, expense reports and receipts enter through the M5 paper inbox pipeline as three more kinds on `IPaperKind`, and land in two new screens and two new reports. Nothing goes online, nothing uses AI, and private details are masked before anything is saved.

## Kinds and destinations

- `TripLogKind` (`trip-log`, goes to the Mileage log), `ExpenseReportKind` (`expense-report`, goes to Expenses) and `ReceiptKind` (`receipt`, attaches as proof of payment) live in their own folders under `OfflineCPA/src/Infrastructure/Papers/Kinds/` with one registration line each in `KindsModule.cs` (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/KindsModule.cs#L8-L22). The M5 receipt stub is replaced; its "Coming next" row is now live.
- The pipeline dispatch changed minimally: `IPaperKindDestination` gained a `KindId` and `AddPaper` picks the destination whose `KindId` matches the confirmed kind from `IEnumerable<IPaperKindDestination>` (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L385-L401). `IPaperKind` gained a default `AddLabel(count)` so the check screen's primary button reads "Add 4 trips to the mileage log" or "Add 5 expenses"; the statement kind keeps the default "Add N entries to the ledger" (repo: OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs#L44-L51). Add also passes `skipRows` to the destination: rows already on file (`IPaperKind.DuplicateNotes`, surfaced per row on the check screen via `PaperReviewDto.RowNotes`) and rows the person left out (`AddPaperRequest.LeftOutRows`) are skipped without shifting row numbers, and the button count excludes them.
- Trip log fields follow IRS Publication 463 chapter 5: the date of each use, the business destination, the business purpose, and the mileage for each business use, kept timely in a log [Moderate 1/1, https://www.irs.gov/publications/p463 chapter 5, Table 5-1 and Table 5-2]. `MileageLogEntry` gained `Destination`, `StartingPoint`, `Vehicle`, `SourcePaperId` and `IsPersonal` (repo: OfflineCPA/src/Domain/Entities/MileageLogEntry.cs#L1-L20). Trip checks: miles are above zero with at most two decimal places (a value with more precision is refused with a plain sentence, never rounded), the odometer readings are optional only as a pair — exactly one reading is refused — and when given must agree with the miles (end not before start, miles within the gap plus 0.05) (repo: OfflineCPA/src/Domain/Entities/MileageLogEntry.cs#L42-L77), every business trip has a purpose (a missing one blocks Add until typed on the check screen or the trip is left out — the screen sends `purposeOverrides` and `leftOutRows` with the Add, side by side as "type a purpose" or "Leave this trip out"), a trip already in the mileage log (same date, destination and miles) is marked "Already in the mileage log" and skipped, and personal trips are kept with `IsPersonal` so the year's total miles exist while never counting as business miles (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/Trip/TripLogKind.cs#L1-L30, OfflineCPA/src/Infrastructure/Papers/Kinds/Trip/TripDestination.cs). TrueBalance never computes a deduction or a mileage rate.
- Expense report fields follow irs.gov "What kind of records should I keep" (payee, amount paid, proof of payment, date incurred, a description) and IRS Publication 583 [Moderate 1/1 each]: date, paid to, amount, business purpose, paid with, receipt kept. The category is picked by the person from the chart, never read from the paper (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/Expense/ExpenseReportKind.cs#L2-L31).
- **No double counting** (`ExpenseMatcher`, repo: OfflineCPA/src/Application/Expenses/ExpenseMatcher.cs#L1-L20): same amount, date within 3 days, payee text similar — but only a business-card or debit-or-bank expense can match a staged statement row or a posted ledger line, and a line already claimed by another expense is skipped, so cash, personal-card and not-known expenses never attach to a card line by coincidence. A matching card expense attaches to the line (`ExpenseRecord.AttachToStagedRow`/`AttachToEntry`, status `Matched`) and posts nothing new. Cash and personal-card expenses post their own balanced entry through `PostSimpleEntry` in `Application.Ledger`, crediting exactly the account the person picked (`ExpenseRecord.CreditAccountId`, validated by type on `PUT /api/expenses/{id}` — asset for cash, liability or equity for a personal card per the person's choice); posting refuses with "Pick the account this came out of first." until then, and the app never chooses by name, order or type alone (repo: OfflineCPA/src/Application/Expenses/Expenses.cs#L2-L23). Changing how the expense was paid or flipping the personal-card choice clears the picked account, and posting looks the picked account up again and refuses it if it is missing, inactive or not the needed type (repo: OfflineCPA/src/Domain/Entities/ExpenseRecord.cs#L1-L30, OfflineCPA/src/Application/Expenses/Expenses.cs#L1-L20). An empty "paid with" column parses as `PaidWith.NotKnown` (status `NeedsPaidWith`, a warning on the check screen), is never assumed to be the business card, and `PUT` accepts `paidWith` while the expense is not posted — picking business card runs the match right then. A row already in Expenses (same date, amount and paid to, any status) is marked "Already in Expenses" and Add skips it. A personal-card expense still cannot post until the person picks one of two plain choices — "Pay me back later" or "Count it as money I put in"; TrueBalance picks neither for them [Inferred; recordkeeping support only].
- Household books need no business purpose; business books still refuse to post without one (repo: OfflineCPA/src/Application/Expenses/Expenses.cs, OfflineCPA/src/Domain/Entities/ExpenseRecord.cs).
- **Money posts once** (`BookLinking`): a record from another screen either posts a new entry or links one already in the books, in one transaction. A later statement import finds the linked entry instead of posting it again (repo: OfflineCPA/src/Application/Ledger/BookLinking.cs, OfflineCPA/src/Application/Imports/TransferGuard.cs). Household money in uses it, and an insurance deposit is moved from income to Healthcare with one entry (repo: OfflineCPA/src/Application/Links/MoneyIn.cs, OfflineCPA/src/Application/Ledger/ExpenseInsurance.cs).
- A business-card expense has a "Which card account?" picker (liability accounts). Picking it re-runs the posted-line match on that card only, so two cards stay apart; it never posts an entry (repo: OfflineCPA/src/Application/Expenses/Expenses.cs#L88-L105).
- Receipts match an existing expense first — any status, including posted, so a receipt for a posted expense attaches to it instead of creating a new one (repo: OfflineCPA/src/Application/Expenses/ExpenseMatcher.cs#L81-L92); otherwise they match a card line only when the receipt says card or bank, or create an expense that still needs a purpose, a category and a paid-with. Attaching a receipt paper sets receipt kept to yes; a paper that says nothing about receipts records receipt kept as no, never yes (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/Receipt/ReceiptDestination.cs#L1-L20, OfflineCPA/src/Infrastructure/Papers/Kinds/Expense/ExpenseDestination.cs). The original stays sealed in the vault; screens show masked text only.

## Stores, endpoints, screens

- `ExpenseRecord` (date, paid to, amount, purpose, paid with, receipt kept, receipt paper id, category account id, credit account id, matched staged row / entry ids, personal-card choice, source paper id, status, posted entry id) is stored through `IExpenseStore`/`EfExpenseStore` (repo: OfflineCPA/src/Domain/Entities/ExpenseRecord.cs#L1-L20). Routes: `GET/POST /api/mileage`, `GET /api/expenses`, `PUT /api/expenses/{id}`, `POST /api/expenses/{id}/post`, and `GET /api/ledger/accounts` (the whole chart with type and active flag, for the pickers) (repo: OfflineCPA/src/Backend/Endpoints/MileageEndpoints.cs#L20-L45, OfflineCPA/src/Backend/Endpoints/ExpenseEndpoints.cs#L15-L35, OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L107-L110). One migration per store, `TripsAndExpenses`, adds the mileage columns and the `Expenses` table including `CreditAccountId` (repo: OfflineCPA/src/Infrastructure/Migrations/20261203124912_TripsAndExpenses.cs#L1-L20, OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261203125100_TripsAndExpenses.cs#L1-L20).
- Screens: `features/mileage/` (table by month, year picker, business and total miles in total and by vehicle, personal trips marked "Personal", manual "Add a trip" form with the same rules) and `features/expenses/` (filters including "needs paid with", inline category picking (active expense accounts only, and the server refuses any other type), a paid-with picker, the two personal-card choices, a "came out of" account picker filtered by type, Post) follow `docs/design/app-theme.md`; the papers check screen renders one column per kind field, per-row "Already in…" notes, and for trip rows without a purpose a side-by-side "Leave this trip out" choice, and only asks for a bank account for statements (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L592-L682).

## Reports

`ReportKind.MileageLog` ("mileage-log": by date, business miles by vehicle and in total, plus "Total miles for the year" with personal trips included, personal rows marked "personal (not business miles)") and `ReportKind.ExpenseList` ("expense-list": by category with receipt kept yes/no) are built in `BuildReport`, exported as CSV and XLSX with the formula-safe cells from PR 75, and added to the CPA packet (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L454-L514) (repo: OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs#L20-L30). Mileage totals are summed exactly, with no rounding, and the report formats miles `0.###` (repo: OfflineCPA/src/Application/Mileage/MileageLog.cs#L22-L40) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L475-L482). Recordkeeping support only; not tax or legal advice.

## The tax-year guard (BG-142)

A trip dated outside the book's tax year is refused before anything is stored, because it would be saved and then hidden by the year filter; books without a tax year yet place no limit. Both doors call the same guard: the manual `AddTrip` and the trip-paper import (`TripDestination`) (repo: OfflineCPA/src/Application/Mileage/TripYearGuard.cs#L9-L17) (repo: OfflineCPA/src/Application/Mileage/MileageLog.cs#L85-L85) (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/Trip/TripDestination.cs#L38-L38). `MileageYearTests` and `TripsAndExpensesTests` hold the refusal and the exact-miles totals (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/MileageYearTests.cs#L21-L25).

## Tests

`Papers/TripsAndExpensesTests.cs` [Tested]: detector scores (trip log ≥ 80 and statement < 40; expense report ≥ 80; receipt ≥ 80 with value-free evidence), odometer/purpose/personal checks, the match rule (only card-paid matches, one claim per statement row, cash never matches, posted credit account picked and credited exactly, wrong-type account refused), not-known paid with (`NeedsPaidWith`, match runs when business card is picked), duplicate rows skipped on re-add, receipt kept never assumed, a receipt attaching to a posted expense, left-out trips, personal trips kept for total miles, the mileage year use case with business and total miles, and the two reports' totals and exports. Frontend: `MileageScreen.test.tsx`, `ExpensesScreen.test.tsx`, `PapersScreen.test.tsx`.

## Change it safely

A fourth kind is a new folder under `Infrastructure/Papers/Kinds/` plus one line in `KindsModule`; if it needs a new destination, give it a `KindId` and register it. Never let a paper pick its own category, and never compute a mileage rate or deduction — the log is the record.

## Audit rows (Release 2)

Creating an expense writes `ExpenseCreated` (13), editing one writes `ExpenseChanged` (14), posting one writes `ExpensePosted` (15), and adding a trip writes `TripCreated` (16); the reports screen labels each of them in the event log (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L18-L21).

## Splits

An expense can be filed under more than one category. Each row carries a split editor and Post is offered only when the lines add up to the expense (repo: OfflineCPA/frontend/src/features/expenses/ExpensesScreen.tsx#L434-L466). The backend posts one entry: one debit line per category and one credit line for the whole amount (repo: OfflineCPA/src/Application/Expenses/Expenses.cs#L222-L247). The entry is built in the ledger namespace (repo: OfflineCPA/src/Application/Ledger/PostSplitEntry.cs#L1-L33), because only ledger namespaces may hold a period or a posting and `LedgerArchitectureTests` rejects the rest. The split maths is shared with the statement sorter (repo: OfflineCPA/frontend/src/shared/splits.ts#L1-L52).

The posted entry keeps the full detail. The expense row keeps its first category only; persisting the per-line split needs a new table and is not built.

## Deleting a trip from the screen (BG-197)

A saved trip can be changed: `PUT /api/mileage/{id}` checks the year lock on the old and new dates and writes a TripChanged audit row (repo: OfflineCPA/src/Application/Mileage/MileageLog.cs#L105-L124).

Each trip row carries a Delete control; it opens a confirm step under the log that names the trip and says an audit row records the delete, and nothing is sent until the person confirms (repo: OfflineCPA/frontend/src/features/mileage/MileageScreen.tsx#L209-L229) (repo: OfflineCPA/frontend/src/features/mileage/MileageScreen.tsx#L249-L295). A locked year refuses the delete through `EnsureOpenForDateAsync`, and the screen shows the server's sentence with the trip still in the log; the delete is audited as `PostRefused` "trip on <date> of <miles> miles deleted" (repo: OfflineCPA/src/Application/Mileage/MileageLog.cs#L126-L138) (repo: OfflineCPA/src/Application/Ledger/ExpenseTripAudit.cs#L66-L72). `MileageScreen.test.tsx` holds the confirm step and the lock refusal; `MileageDeleteRouteTests` holds the route (repo: OfflineCPA/frontend/src/features/mileage/MileageScreen.test.tsx#L131-L175).

## Two port defaults the trip and expense kinds keep (v1.0.2)

The paper port gained two members for the statement kind and left these kinds alone: `NotRead` returns nothing, so a trip log or an expense report still reads every row it maps or refuses the whole paper, and `MissingNeeded` keeps the "every needed field must resolve" rule these kinds already relied on (repo: OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs#L66-L112). Nothing in `TripLogKind` or `ExpenseReportKind` changed; their layout-pack tests and route tests pass unchanged (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/RealWorldLayouts/RealWorldLayoutPackTests.cs#L215-L250).

## When the matched card line goes away (BG-300)

Discarding an import releases every expense matched to its rows, in the same save: the expense returns to needs paid with and keeps its category and purpose. The exception is a row that only repeats a posted card line: the expense then moves to the posted entry and stays matched, and the expense list and Post give the same answer before any discard (repo: OfflineCPA/src/Application/Imports/TransferGuard.cs#L79-L126) (repo: OfflineCPA/src/Application/Ledger/DiscardStagedBatch.cs#L47-L64). Expenses that an older version left matched to a discarded row are released when they are read, edited or posted (repo: OfflineCPA/src/Application/Expenses/Expenses.cs#L40-L44).

## Hotel receipts and the CPA packet (BG-310, TD-099)

A lodging expense under $75 with no receipt gets an "if this was a hotel stay" reminder, judged by the payee, purpose or category name (repo: OfflineCPA/frontend/src/features/expenses/ExpensesScreen.tsx#L41-L44).

The CPA packet also holds the chart of accounts, and for sole-proprietor books the Schedule C map (repo: OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs#L61-L66).
