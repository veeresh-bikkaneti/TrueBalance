---
checked:
  OfflineCPA/src/Infrastructure/Papers/Kinds/KindsModule.cs:9141a9f124843da35deb33b263970372db0873c2
  OfflineCPA/src/Application/Papers/PaperUseCases.cs:450ac393ade336f993ae157159497f87a848ec92
  OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs:428144f18a6db309aac07291f810ac7c1ce19e52
  OfflineCPA/src/Domain/Entities/MileageLogEntry.cs:fffe77b86e47d16209ff524b36adfb464fe63729
  OfflineCPA/src/Infrastructure/Papers/Kinds/Trip/TripLogKind.cs:ddd9eaa8722121bba6b0ba9ab3f928ed78aa7512
  OfflineCPA/src/Infrastructure/Papers/Kinds/Expense/ExpenseReportKind.cs:80ef21133eae337df558f26d712f5e9df0eb5636
  OfflineCPA/src/Application/Expenses/ExpenseMatcher.cs:37c832a89bca7a0d6641e8fe069ed9f0e8ea0a88
  OfflineCPA/src/Application/Expenses/Expenses.cs:79e33337751d8b551aae5626ea86dc6f0eadd347
  OfflineCPA/src/Infrastructure/Papers/Kinds/Receipt/ReceiptDestination.cs:44b2aab03c48f2e66a5533bf2e468c551007030c
  OfflineCPA/src/Domain/Entities/ExpenseRecord.cs:00902b4ed727b5c60cea0a20f6b345daf8307712
  OfflineCPA/src/Backend/Endpoints/MileageEndpoints.cs:9e655eebf655a596519154981a518a3b0a2423b9
  OfflineCPA/src/Backend/Endpoints/ExpenseEndpoints.cs:28db61ae06a614f46f7ad8c82eb3fff1236a4100
  OfflineCPA/src/Infrastructure/Migrations/20261203110604_TripsAndExpenses.cs:f4bb2aed5ded2deb4157f8a62a4f4d93110dfc51
  OfflineCPA/frontend/src/features/papers/PapersScreen.tsx:7a97934d9c704afb9937045c945861443ab012dc
  OfflineCPA/src/Application/Reports/BuildReport.cs:bb3879a700df15ba2dda74f5c4b25a08546700f3
  OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs:8bd7843ccd6b443663a959f817d4b465b85ed6c4
---

# Trips and expenses (slice M6)

Trip logs, expense reports and receipts enter through the M5 paper inbox pipeline as three more kinds on `IPaperKind`, and land in two new screens and two new reports. Nothing goes online, nothing uses AI, and private details are masked before anything is saved.

## Kinds and destinations

- `TripLogKind` (`trip-log`, goes to the Mileage log), `ExpenseReportKind` (`expense-report`, goes to Expenses) and `ReceiptKind` (`receipt`, attaches as proof of payment) live in their own folders under `OfflineCPA/src/Infrastructure/Papers/Kinds/` with one registration line each in `KindsModule.cs` (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/KindsModule.cs#L8-L22). The M5 receipt stub is replaced; its "Coming next" row is now live.
- The pipeline dispatch changed minimally: `IPaperKindDestination` gained a `KindId` and `AddPaper` picks the destination whose `KindId` matches the confirmed kind from `IEnumerable<IPaperKindDestination>` (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L317-L345). `IPaperKind` gained a default `AddLabel(count)` so the check screen's primary button reads "Add 4 trips to the mileage log" or "Add 5 expenses"; the statement kind keeps the default "Add N entries to the ledger" (repo: OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs#L38-L45).
- Trip log fields follow IRS Publication 463 chapter 5: the date of each use, the business destination, the business purpose, and the mileage for each business use, kept timely in a log [Moderate 1/1, https://www.irs.gov/publications/p463 chapter 5, Table 5-1 and Table 5-2]. `MileageLogEntry` gained `Destination`, `StartingPoint`, `Vehicle`, `SourcePaperId` and `IsPersonal` (repo: OfflineCPA/src/Domain/Entities/MileageLogEntry.cs#L1-L20). Trip checks: odometer adds up (miles equal end minus start to one decimal, no overlaps), every business trip has a purpose (a missing one blocks Add until typed on the check screen or the trip is left out — the screen sends `purposeOverrides` with the Add), personal trips stay out of business miles and show as "Left out" (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/Trip/TripLogKind.cs#L1-L30). TrueBalance never computes a deduction or a mileage rate.
- Expense report fields follow irs.gov "What kind of records should I keep" (payee, amount paid, proof of payment, date incurred, a description) and IRS Publication 583 [Moderate 1/1 each]: date, paid to, amount, business purpose, paid with, receipt kept. The category is picked by the person from the chart, never read from the paper (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/Expense/ExpenseReportKind.cs#L1-L30).
- **No double counting** (`ExpenseMatcher`, repo: OfflineCPA/src/Application/Expenses/ExpenseMatcher.cs#L1-L20): same amount, date within 3 days, payee text similar. A card-paid expense that matches a staged statement row or a posted ledger line attaches to it (`ExpenseRecord.AttachToStagedRow`/`AttachToEntry`, status `Matched`) and posts nothing new; the check screen says so. Cash and personal-card expenses with no match post their own balanced entry through `PostSimpleEntry` in `Application.Ledger` (repo: OfflineCPA/src/Application/Expenses/Expenses.cs#L1-L20). A personal-card expense cannot post until the person picks one of two plain choices — "Pay me back later" (credits a liability account) or "Count it as money I put in" (credits an equity account); TrueBalance picks neither for them [Inferred; recordkeeping support only].
- Receipts match an existing expense first (the receipt paper id attaches to it); otherwise they match a card line, or create an expense that still needs a purpose and a category (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/Receipt/ReceiptDestination.cs#L1-L20). The original stays sealed in the vault; screens show masked text only.

## Stores, endpoints, screens

- `ExpenseRecord` (date, paid to, amount, purpose, paid with, receipt kept, receipt paper id, category account id, matched staged row / entry ids, personal-card choice, source paper id, status, posted entry id) is stored through `IExpenseStore`/`EfExpenseStore` (repo: OfflineCPA/src/Domain/Entities/ExpenseRecord.cs#L1-L20). Routes: `GET/POST /api/mileage`, `GET /api/expenses`, `PUT /api/expenses/{id}`, `POST /api/expenses/{id}/post` (repo: OfflineCPA/src/Backend/Endpoints/MileageEndpoints.cs#L20-L45, OfflineCPA/src/Backend/Endpoints/ExpenseEndpoints.cs#L15-L35). One migration per store, `TripsAndExpenses`, adds the mileage columns and the `Expenses` table (repo: OfflineCPA/src/Infrastructure/Migrations/20261203110604_TripsAndExpenses.cs#L1-L20).
- Screens: `features/mileage/` (table by month, year picker, totals by vehicle, manual "Add a trip" form with the same rules) and `features/expenses/` (filters, inline category picking, the two personal-card choices, Post) follow `docs/design/app-theme.md`; the papers check screen renders one column per kind field and only asks for a bank account for statements (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L470-L540).

## Reports

`ReportKind.MileageLog` ("mileage-log": by date, business miles by vehicle and in total, personal trips marked "left out") and `ReportKind.ExpenseList` ("expense-list": by category with receipt kept yes/no) are built in `BuildReport`, exported as CSV and XLSX with the formula-safe cells from PR 75, and added to the CPA packet (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L200-L250) (repo: OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs#L20-L30). Recordkeeping support only; not tax or legal advice.

## Tests

`Papers/TripsAndExpensesTests.cs` [Tested]: detector scores (trip log ≥ 80 and statement < 40; expense report ≥ 80; receipt ≥ 80 with value-free evidence), odometer/purpose/personal checks, the match rule (matched card expense attaches and posts nothing; cash posts one balanced entry; personal card waits for the choice), receipt attach-or-create, the mileage year use case, and the two reports' totals and exports. Frontend: `MileageScreen.test.tsx`, `ExpensesScreen.test.tsx`.

## Change it safely

A fourth kind is a new folder under `Infrastructure/Papers/Kinds/` plus one line in `KindsModule`; if it needs a new destination, give it a `KindId` and register it. Never let a paper pick its own category, and never compute a mileage rate or deduction — the log is the record.
