---
checked:
  tax-maps/1120s-2026.json: f15392b7d21671a166bc114d88bcf0b2e52af316
  tax-maps/schedule-c-2026.json: 0682db949270a7cacfd8858c05cd35e1083d96d3
  tax-maps/years/2026.json: e6d58b27631ff679f650d6193dbc9878f4e7bb05
  docs/tax-facts.md: c79fa04c6d944f87cc2fdbda1288feaadbbef480
  OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs: 13d82ad08591c0bb21e0e5c713947f8b1d0a8db5
  OfflineCPA/src/Application/Charts/TaxMap.cs: 4dc1e6df0e4011029727172546fcfdca698d601e
  OfflineCPA/src/Application/Charts/GetActiveTaxMap.cs: 30a4827bbe9cbbd4ca07f15b84e9ced489c34109
  OfflineCPA/src/Infrastructure/TaxMaps/TaxMapValidator.cs: 7450f184bae0286fba30d0860b155721c8875f4b
  OfflineCPA/src/Domain/Entities/MileageLogEntry.cs: 97d148d4f93b099d467665b3d642a719b59fdac8
  OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs: ba552e818f292f4cf2867b80487ebb5c52a7fda9
  OfflineCPA/src/Infrastructure/Services/ServicesModule.cs: 410217432b6871b0d41edb2b43e9a2b63aa5d98f
  OfflineCPA/src/Infrastructure/Services/ContentFolder.cs: 8d823d76c69acb2e4f38ee8ea74c80c1091cb137
  .github/workflows/ci.yml: e53c64207f6b8827f6c14bf62860530f7e93c1eb
  OfflineCPA/docker-compose.yml: bf787f349e19e2ea266c10a9dc5f17cf1f114962
  OfflineCPA/src/Backend/Dockerfile: 4291a2bdceb5a78cc6b42bf0379ff01ab31da483
  OfflineCPA/src/Application/Reports/BuildReport.cs: a71a82f69ab900413065af004fe8af97d882e7dc
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: 979a6dec29be6d8e622e6e775b187b2105c4fb74
  OfflineCPA/frontend/src/features/reports/ScheduleCMapPanel.tsx: dbc5120db6e8024d7ce4178e02172257cc1489a1
  OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx: 3ff3f02d238f9f2d91921b2944be05690b58004d
  OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs: 4226975581f945fb46c209ec8d22133d7bd99272
  OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs: e1ac1566e981004ddd893155086f8f204956267e
---
# Tax maps

A tax map says which form line each seeded account belongs to, for one chart and one tax year. It is recordkeeping help for a CPA, not tax advice.

## Files

Each `tax-maps/*.json` file holds a form, chart, tax year, sources, lines with a confidence tag, and accounts keyed by four-digit code (repo: tax-maps/1120s-2026.json#L1-L8). The 1120-S numbers were checked against the 2025 form (repo: tax-maps/1120s-2026.json#L1-L8); the Schedule C numbers against the 2026 form (repo: tax-maps/schedule-c-2026.json#L1-L8). Yearly figures sit in `tax-maps/years/`: the 2026 1099 threshold is 2000 (repo: tax-maps/years/2026.json#L1-L11).

Account 5630 (employer payroll taxes) on the S corporation chart maps to line 12 (`1120S-12`), tagged [Inferred]: the instructions do not name these taxes (repo: tax-maps/1120s-2026.json#L1-L12). An older book's 5630 still on `1120S-NONE` is moved when it opens; a line a person chose stays (BG-125).

## Code

`JsonTaxMapCatalog` finds a map by chart and year and reads the 1099 threshold (repo: OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs#L11-L30). `TaxMap` also carries `LineOrder`, the order of the `lines` array in the map JSON, so a report can walk the form top to bottom (repo: OfflineCPA/src/Application/Charts/TaxMap.cs#L11-L11). `GetActiveTaxMap` picks the map named by the book settings (repo: OfflineCPA/src/Application/Charts/GetActiveTaxMap.cs#L6-L11). `TaxMapValidator` returns one message per problem in a file (repo: OfflineCPA/src/Infrastructure/TaxMaps/TaxMapValidator.cs#L17-L67). `MileageLogEntry` requires a purpose, and miles that fit between the odometer readings (repo: OfflineCPA/src/Domain/Entities/MileageLogEntry.cs#L17-L42). No route or screen uses the mileage log yet.

Books seeded before this change have no book settings row until setup records the chart and year (prompt 10); today the seeder writes the row when it runs (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L100).

## Checks and packaging

The catalog reads the maps from `tax-maps` under `ContentFolder.Root`, so the desktop exe, which has no loose folders, unpacks them from inside itself (repo: OfflineCPA/src/Infrastructure/Services/ServicesModule.cs#L13) (repo: OfflineCPA/src/Infrastructure/Services/ContentFolder.cs#L1-L11). CI runs the schema check as its own step (repo: .github/workflows/ci.yml#L23-L24). The container build reads the repo-root maps through a second build context (repo: OfflineCPA/docker-compose.yml#L24-L25) (repo: OfflineCPA/src/Backend/Dockerfile#L9).

## Schedule C mapping report (BG-136)

`GET /api/reports/schedule-c-map` answers report kind `ScheduleCMap`. Sole-proprietor books get the Schedule C form layout (SC1 plus the SC1b council fixes and the PR 161 review notes, `SolePropScheduleCMapAsync`): header rows (business name, tax year, basis labelled "Basis as recorded; your preparer confirms line F.", lock status with the not-locked warning "Numbers can still change until you lock the year"), a headline row that reads "Draft line 29, before N unmapped account(s) ($X)" while any account is unmapped and the plain line 29 once all are mapped (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L714-L719), one readiness row that reads "Ready for your CPA" only when the year is locked, every income and expense account is mapped and no unimported paper sits in the inbox, "Not ready for your CPA" while any of those fails, and "Draft" when the only blocker is the cash-basis warning (BG-153/BG-154, repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L448-L464); on the cash basis an open payable or receivable (AccountKind.Payable or Receivable only — a payroll liability never counts) adds the warning "Cash basis: you have unpaid bills or money customers still owe recorded (Accounts Payable / Accounts Receivable). These numbers include them; on cash basis they count only when paid. Your preparer can adjust." to Schedule C and the P&L and keeps the readiness a draft (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L50-L53) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L98-L113), while an unimported paper adds a warning row naming the count (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L527-L541), a to-do row per unmapped income or expense account reading "See what's in {account}, then pick a line", balance-sheet accounts excluded on purpose as one summed row per kind — the kind is set explicitly by the seeded chart (`AccountKind`: bank, receivable, inventory, fixed asset, accumulated depreciation, credit card, payable, payroll liability, loan, owner draws, owner contributions; a null kind reads as not sure, repo: OfflineCPA/src/Domain/Enums/AccountKind.cs#L1-L17) — with rows for bank accounts, money customers owe, inventory, fixed-asset purchases (debits only) and assets sold or retired, accumulated depreciation, credit cards, bills owed, payroll liabilities, loan money received and principal, owner draws and contributions as two separate rows, and a not-sure fallback, each showing an amount or "none found" when the kind had no activity (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L495-L547), Parts I, II and V in the map's line order with one subtotal per line with activity, the computed lines 3, 5, 7, 28 and 29 (line 3 = 1 − 2, line 5 = 3 − 4, line 7 = 5 + 6; repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L475-L487), preparer note rows under lines 1, 4, 9, 13, 24b, 26 and 27a, a payroll warning row when line 26 > 0 and line 23 = 0 (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L673-L684), and a tie-out that opens with one plain sentence built from the real numbers and walks the books' P&L net income plus the nondeductible meals share plus the unmapped items, then takes out income and expense accounts mapped to SCHC-NONE (the step "Take out items not on Schedule C (not deductible)", with those accounts listed under it) to reach line 29, naming the causing accounts when the difference is not zero (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L742-L798). Lines 28 and 29 carry "(not final)" while any account is unmapped. Meals stay recorded at 100% with the 50% deductible share (IRS Pub 463, Schedule C line 24b); the notes name the 80% DOT hours-of-service rate for the preparer, and the math stays at 50%. A records footer closes the report: "Keep receipts, invoices, deposit slips and canceled checks, generally for 3 years (IRS Pub 583)" (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L809-L812). The map labels are word-for-word from the 2026 form (repo: tax-maps/schedule-c-2026.json#L1-L86), including the new line 6 "Other income, including federal and state gasoline or fuel tax credit or refund" with its own seeded income account 4100. Every other chart keeps the PR 159 layout — one row per account, a total per line, unmapped accounts named apart (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L357-L441). `GET /api/reports/schedule-c-map/drill-down` answers the read-only, masked transactions behind one line or one account (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L77-L77) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L829-L829). The CSV export carries the same rows through the formula-safe exporter. Mockup rev 5 (`docs/mockups/schedule-c-map.html`) matches the council fixes the owner approved on Dec 18 and his PR 161 review notes, and the screen is built: `ScheduleCMapPanel` renders the rows by section with the draft/ready headline (muted while draft), the payroll warning row, the lock banner, the to-do and excluded panels, the worksheet, the tie-out sentence and step table with the SCHC-NONE listings, the records footer, a keyboard-operable read-only drill-down (a to-do opens the drill-down first, then the mapping flow) and Download CSV (repo: OfflineCPA/frontend/src/features/reports/ScheduleCMapPanel.tsx#L134-L188), wired into the Reports tab picker (repo: OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx#L29-L29); the drill-down honours month and quarter ranges like the main route (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L78-L78). `ScheduleCMapTests` holds the form order, the line 3/5/7 math, the Part V itemization and its line 48 total, the tie-out at 0.00 including the SCHC-NONE take-out step, the draft vs ready headline, the payroll warning conditions, each note row, the kind-based excluded rows, the lock rows, the drill-down (including a month range) and the CSV rows with the formula-safety sweep (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs#L29-L46).

## Change it safely

For a new year, add a map file per chart with the new `taxYear` and a file in `years/`. No code changes. Keep each account code in the seed and the map pointing at the same line. See [[charts-of-accounts]].

## 1510 Accumulated Depreciation

The 1120-S map gives 1510 the `1120S-NONE` line, so the chart test passes and the CPA packet shows no line for it until a source names one (repo: tax-maps/1120s-2026.json#L46-L48).

## Report warnings reach the screen whole (BG-198)

The warnings array is app-written text: "N staged statement row(s) have not been posted to the ledger", the trial-balance imbalance, the cash-basis note and the unreconciled note. They are returned without the PII masker, so the screen prints the sentence the builder wrote rather than a humanized mask token (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L108-L142) (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L56-L70). `ReportWarningTextRouteTests` asserts the whole sentence over HTTP from fresh books (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs#L26-L47).
