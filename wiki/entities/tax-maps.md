---
checked:
  OfflineCPA/src/Domain/Enums/AccountKind.cs: a0d5b83ac47a28b28fc35fca8948d6cd5e7a173f
  tax-maps/1120s-2026.json: 8020eac2064e540bafba0bcf0b7c25692086a84e
  tax-maps/schedule-c-2026.json: cc62de41999ea4fa3bb32bf456e052cf8548c3cd
  tax-maps/years/2026.json: d40653e44de6195f6189ef1d0ea496ab26c34e7b
  docs/tax-facts.md: 197e28abdfcfc29bc6ee01387a8acdbd17ca3ba0
  OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs: e8cb3f209b6e5ac52814fc0cd30035ec34ec56f4
  OfflineCPA/src/Application/Charts/TaxMap.cs: 4dc1e6df0e4011029727172546fcfdca698d601e
  OfflineCPA/src/Application/Charts/GetActiveTaxMap.cs: 30a4827bbe9cbbd4ca07f15b84e9ced489c34109
  OfflineCPA/src/Infrastructure/TaxMaps/TaxMapValidator.cs: 7450f184bae0286fba30d0860b155721c8875f4b
  OfflineCPA/src/Domain/Entities/MileageLogEntry.cs: ef5b3917464842df6a386a9f94044c012e425f00
  OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs: 1c99831fec9ea6253eb5317adc331239a2e4c665
  OfflineCPA/src/Infrastructure/Services/ServicesModule.cs: 410217432b6871b0d41edb2b43e9a2b63aa5d98f
  OfflineCPA/src/Infrastructure/Services/ContentFolder.cs: 8d823d76c69acb2e4f38ee8ea74c80c1091cb137
  .github/workflows/ci.yml: 777dce4f9e63a2ef846d2fcf59fcd7b6168ba2a6
  OfflineCPA/docker-compose.yml: bf787f349e19e2ea266c10a9dc5f17cf1f114962
  OfflineCPA/src/Backend/Dockerfile: 4291a2bdceb5a78cc6b42bf0379ff01ab31da483
  OfflineCPA/src/Application/Reports/ReportModels.cs: 3ed3ad0a72e0442765e6ee8de9e5a43057d38acb
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: 79af9c3ddc9681fbf64a084650c059b27443d01a
  OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx: 75cabc949ae702b451ee3f17a635ff6bc430e811
  OfflineCPA/frontend/src/features/reports/ScheduleCMapPanel.tsx: 74aa4c3f6b46e20005fcc94dbf2490c386387b17
  OfflineCPA/src/Application/Reports/BuildReport.cs: 08539c80f94edd2ad8621d12a761a28f8aff53b1
  docs/mockups/schedule-c-map.html: e7f56a8368cfd304821116dac3e849bac1f45ae0
  OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs: cc3e3d8f92923079d5ab7a0d1734554dd59445c2
  OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs: 3fd24f99aca514b5f5e37dd0ddee18b46ce6a0fe
---
# Tax maps

A tax map says which form line each seeded account belongs to, for one chart and one tax year. It is recordkeeping help for a CPA, not tax advice.

## Files

Each `tax-maps/*.json` file holds a form, chart, tax year, sources, lines with a confidence tag, and accounts keyed by four-digit code (repo: tax-maps/1120s-2026.json#L1-L8). The 1120-S numbers were checked against the 2025 form (repo: tax-maps/1120s-2026.json#L1-L8); the Schedule C numbers against the 2026 form (repo: tax-maps/schedule-c-2026.json#L1-L8). Yearly figures sit in `tax-maps/years/`: the 2026 1099 threshold is 2000 (repo: tax-maps/years/2026.json#L1-L7).

Account 5630 (employer payroll taxes) on the S corporation chart maps to `1120S-NONE`: no irs.gov text checked so far names a Form 1120-S line for it (repo: docs/tax-facts.md#L55-L55).

## Code

`JsonTaxMapCatalog` finds a map by chart and year and reads the 1099 threshold (repo: OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs#L11-L30). `TaxMap` also carries `LineOrder`, the order of the `lines` array in the map JSON, so a report can walk the form top to bottom (repo: OfflineCPA/src/Application/Charts/TaxMap.cs#L11-L11). `GetActiveTaxMap` picks the map named by the book settings (repo: OfflineCPA/src/Application/Charts/GetActiveTaxMap.cs#L6-L11). `TaxMapValidator` returns one message per problem in a file (repo: OfflineCPA/src/Infrastructure/TaxMaps/TaxMapValidator.cs#L17-L67). `MileageLogEntry` requires a purpose, and miles that fit between the odometer readings (repo: OfflineCPA/src/Domain/Entities/MileageLogEntry.cs#L17-L29). No route or screen uses the mileage log yet.

Books seeded before this change have no book settings row until setup records the chart and year (prompt 10); today the seeder writes the row when it runs (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L95).

## Checks and packaging

The catalog reads the maps from `tax-maps` under `ContentFolder.Root`, so the desktop exe, which has no loose folders, unpacks them from inside itself (repo: OfflineCPA/src/Infrastructure/Services/ServicesModule.cs#L13) (repo: OfflineCPA/src/Infrastructure/Services/ContentFolder.cs#L1-L11). CI runs the schema check as its own step (repo: .github/workflows/ci.yml#L20-L21). The container build reads the repo-root maps through a second build context (repo: OfflineCPA/docker-compose.yml#L24-L25) (repo: OfflineCPA/src/Backend/Dockerfile#L9).

## Schedule C mapping report (BG-136)

`GET /api/reports/schedule-c-map` answers report kind `ScheduleCMap`. Sole-proprietor books get the Schedule C form layout (SC1 plus the SC1b council fixes and the PR 161 review notes, `SolePropScheduleCMapAsync`): header rows (business name, tax year, basis labelled "Basis as recorded; your preparer confirms line F.", lock status with the not-locked warning "Numbers can still change until you lock the year"), a headline row that reads "Draft line 29, before N unmapped account(s) ($X)" while any account is unmapped and the plain line 29 once all are mapped (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L607-L612), one readiness row that reads "Ready for your CPA" only when the year is locked, every income and expense account is mapped and no unimported paper sits in the inbox, "Not ready for your CPA" while any of those fails, and "Draft" when the only blocker is the cash-basis warning (BG-153/BG-154, repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L433-L449); on the cash basis an open payable or receivable (AccountKind.Payable or Receivable only — a payroll liability never counts) adds the warning "Cash basis: you have unpaid bills or money customers still owe recorded (Accounts Payable / Accounts Receivable). These numbers include them; on cash basis they count only when paid. Your preparer can adjust." to Schedule C and the P&L and keeps the readiness a draft (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L44-L47) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L71-L86), while an unimported paper adds a warning row naming the count (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L445-L449), a to-do row per unmapped income or expense account reading "See what's in {account}, then pick a line", balance-sheet accounts excluded on purpose as one summed row per kind — the kind is set explicitly by the seeded chart (`AccountKind`: bank, receivable, inventory, fixed asset, accumulated depreciation, credit card, payable, payroll liability, loan, owner draws, owner contributions; a null kind reads as not sure, repo: OfflineCPA/src/Domain/Enums/AccountKind.cs#L1-L17) — with rows for bank accounts, money customers owe, inventory, fixed-asset purchases (debits only) and assets sold or retired, accumulated depreciation, credit cards, bills owed, payroll liabilities, loan money received and principal, owner draws and contributions as two separate rows, and a not-sure fallback, each showing an amount or "none found" when the kind had no activity (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L420-L455), Parts I, II and V in the map's line order with one subtotal per line with activity, the computed lines 3, 5, 7, 28 and 29 (line 3 = 1 − 2, line 5 = 3 − 4, line 7 = 5 + 6; repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L460-L472), preparer note rows under lines 1, 4, 9, 13, 24b, 26 and 27a, a payroll warning row when line 26 > 0 and line 23 = 0 (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L569-L577), and a tie-out that opens with one plain sentence built from the real numbers and walks the books' P&L net income plus the nondeductible meals share plus the unmapped items, then takes out income and expense accounts mapped to SCHC-NONE (the step "Take out items not on Schedule C (not deductible)", with those accounts listed under it) to reach line 29, naming the causing accounts when the difference is not zero (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L629-L680). Lines 28 and 29 carry "(not final)" while any account is unmapped. Meals stay recorded at 100% with the 50% deductible share (IRS Pub 463, Schedule C line 24b); the notes name the 80% DOT hours-of-service rate for the preparer, and the math stays at 50%. A records footer closes the report: "Keep receipts, invoices, deposit slips and canceled checks, generally for 3 years (IRS Pub 583)" (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L691-L694). The map labels are word-for-word from the 2026 form (repo: tax-maps/schedule-c-2026.json#L1-L84), including the new line 6 "Other income, including federal and state gasoline or fuel tax credit or refund" with its own seeded income account 4100. Every other chart keeps the PR 159 layout — one row per account, a total per line, unmapped accounts named apart (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L301-L367). `GET /api/reports/schedule-c-map/drill-down` answers the read-only, masked transactions behind one line or one account (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L77-L77) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L711-L711). The CSV export carries the same rows through the formula-safe exporter. Mockup rev 5 (`docs/mockups/schedule-c-map.html`) matches the council fixes the owner approved on Dec 18 and his PR 161 review notes, and the screen is built: `ScheduleCMapPanel` renders the rows by section with the draft/ready headline (muted while draft), the payroll warning row, the lock banner, the to-do and excluded panels, the worksheet, the tie-out sentence and step table with the SCHC-NONE listings, the records footer, a keyboard-operable read-only drill-down (a to-do opens the drill-down first, then the mapping flow) and Download CSV (repo: OfflineCPA/frontend/src/features/reports/ScheduleCMapPanel.tsx#L131-L185), wired into the Reports tab picker (repo: OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx#L29-L29); the drill-down honours month and quarter ranges like the main route (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L78-L78). `ScheduleCMapTests` holds the form order, the line 3/5/7 math, the Part V itemization and its line 48 total, the tie-out at 0.00 including the SCHC-NONE take-out step, the draft vs ready headline, the payroll warning conditions, each note row, the kind-based excluded rows, the lock rows, the drill-down (including a month range) and the CSV rows with the formula-safety sweep (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs#L29-L46).

## Change it safely

For a new year, add a map file per chart with the new `taxYear` and a file in `years/`. No code changes. Keep each account code in the seed and the map pointing at the same line. See [[charts-of-accounts]].

## 1510 Accumulated Depreciation

The 1120-S map gives 1510 the `1120S-NONE` line, so the chart test passes and the CPA packet shows no line for it until a source names one (repo: tax-maps/1120s-2026.json#L46-L48). Account 5630 stays unmapped for the same reason.

## Report warnings reach the screen whole (BG-198)

The warnings array is app-written text: "N staged statement row(s) have not been posted to the ledger", the trial-balance imbalance, the cash-basis note and the unreconciled note. They are returned without the PII masker, so the screen prints the sentence the builder wrote rather than a humanized mask token (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L81-L115) (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L56-L70). `ReportWarningTextRouteTests` asserts the whole sentence over HTTP from fresh books (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs#L26-L47).
