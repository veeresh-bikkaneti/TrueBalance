---
checked:
  tax-maps/1120s-2026.json: 8020eac2064e540bafba0bcf0b7c25692086a84e
  tax-maps/schedule-c-2026.json: d8389472b97aa71e5e2abd685a09db9745feb0a2
  tax-maps/years/2026.json: d40653e44de6195f6189ef1d0ea496ab26c34e7b
  docs/tax-facts.md: 26b04551bc7240ed01b0fa54cc4f9f063c9f170c
  OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs: e8cb3f209b6e5ac52814fc0cd30035ec34ec56f4
  OfflineCPA/src/Application/Charts/TaxMap.cs: 4dc1e6df0e4011029727172546fcfdca698d601e
  OfflineCPA/src/Application/Charts/GetActiveTaxMap.cs: 30a4827bbe9cbbd4ca07f15b84e9ced489c34109
  OfflineCPA/src/Infrastructure/TaxMaps/TaxMapValidator.cs: 7450f184bae0286fba30d0860b155721c8875f4b
  OfflineCPA/src/Domain/Entities/MileageLogEntry.cs: fffe77b86e47d16209ff524b36adfb464fe63729
  OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs: 69269cacf929fa4f1bd5d22715738dcd55d2073f
  OfflineCPA/src/Infrastructure/Services/ServicesModule.cs: 410217432b6871b0d41edb2b43e9a2b63aa5d98f
  OfflineCPA/src/Infrastructure/Services/ContentFolder.cs: 8d823d76c69acb2e4f38ee8ea74c80c1091cb137
  .github/workflows/ci.yml: 777dce4f9e63a2ef846d2fcf59fcd7b6168ba2a6
  OfflineCPA/docker-compose.yml: bf787f349e19e2ea266c10a9dc5f17cf1f114962
  OfflineCPA/src/Backend/Dockerfile: 4291a2bdceb5a78cc6b42bf0379ff01ab31da483
  OfflineCPA/src/Application/Reports/ReportModels.cs: 3ed3ad0a72e0442765e6ee8de9e5a43057d38acb
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: 7c37ba8e2d5d8f4bff9cc6133333f248ff780121
  OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx: 159cf7621fe76dd87d3dd5cb2228a126fb2663bc
  OfflineCPA/frontend/src/features/reports/ScheduleCMapPanel.tsx: 4a8ab38a5b286d21db8316f5c21a6168c7adf69e
  OfflineCPA/src/Application/Reports/BuildReport.cs: 21804ecf46fd55f3d64c46828671e59acaa8e314
  docs/mockups/schedule-c-map.html: 3ea19d12079a43365df00aef9144a80eeccda4fd
  OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs: 6579f110d03e5965f0d51fd9fd9b449f79fabd7f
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

`GET /api/reports/schedule-c-map` answers report kind `ScheduleCMap`. Sole-proprietor books get the Schedule C form layout (SC1, `SolePropScheduleCMapAsync`): header rows (business name, tax year, basis, lock status with the not-locked warning "Numbers can still change until you lock the year"), one readiness row ("Ready for your CPA" / "Not ready for your CPA"), a to-do row per unmapped income or expense account, balance-sheet accounts excluded on purpose with their amounts (owner draws and contributions, loan principal, asset purchases marked "goes to depreciation, preparer to handle"), Parts I, II and V in the map's line order with one subtotal per line with activity, the computed lines 7, 28 and 29, and a tie-out that walks the books' P&L net income plus the nondeductible meals share plus the unmapped items to line 29, naming the causing accounts when the difference is not zero (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L367-L550). Meals stay recorded at 100% with the 50% deductible share (IRS Pub 463, Schedule C line 24b). Every other chart keeps the PR 159 layout — one row per account, a total per line, unmapped accounts named apart (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L301-L357). `GET /api/reports/schedule-c-map/drill-down` answers the read-only, masked transactions behind one line or one account (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L77-L77) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L561-L561). The CSV export carries the same rows through the formula-safe exporter. Mockup rev 3 (`docs/mockups/schedule-c-map.html`) was OK'd by the owner and the screen is built: `ScheduleCMapPanel` renders the rows by section with the lock banner, the to-do and excluded panels, the worksheet, the tie-out, a keyboard-operable read-only drill-down and Download CSV (repo: OfflineCPA/frontend/src/features/reports/ScheduleCMapPanel.tsx#L212-L212), wired into the Reports tab picker (repo: OfflineCPA/frontend/src/features/reports/ReportsScreen.tsx#L29-L29); the drill-down honours month and quarter ranges like the main route (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L78-L78). `ScheduleCMapTests` holds the form order and the line 7/28/29 math, the Part V itemization, the tie-out at 0.00, readiness, the excluded rows, the lock rows, the drill-down (including a month range) and the CSV rows (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs#L135-L135).

## Change it safely

For a new year, add a map file per chart with the new `taxYear` and a file in `years/`. No code changes. Keep each account code in the seed and the map pointing at the same line. See [[charts-of-accounts]].

## 1510 Accumulated Depreciation

The 1120-S map gives 1510 the `1120S-NONE` line, so the chart test passes and the CPA packet shows no line for it until a source names one (repo: tax-maps/1120s-2026.json#L46-L48). Account 5630 stays unmapped for the same reason.