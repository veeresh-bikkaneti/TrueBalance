---
checked:
  tax-maps/1120s-2026.json: 8020eac2064e540bafba0bcf0b7c25692086a84e
  tax-maps/schedule-c-2026.json: d8389472b97aa71e5e2abd685a09db9745feb0a2
  tax-maps/years/2026.json: d40653e44de6195f6189ef1d0ea496ab26c34e7b
  docs/tax-facts.md: 26b04551bc7240ed01b0fa54cc4f9f063c9f170c
  OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs: ea03a70c1e7b9bdc0d4bb5769d09ba88c2c3d0ed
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
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: ab2cf8ae6930e6d6ba6c079baf6701fb50e28b44
  OfflineCPA/src/Application/Reports/BuildReport.cs: 55d068a023714c4473e6765cd6f8092ab0d9fdc8
  docs/mockups/schedule-c-map.html: cc5dec010fde0e4625fc72f0441b262869fe9cf1
  OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs: 57f1dd3675948e58e5b27121c3b9e786fd38795d
---
# Tax maps

A tax map says which form line each seeded account belongs to, for one chart and one tax year. It is recordkeeping help for a CPA, not tax advice.

## Files

Each `tax-maps/*.json` file holds a form, chart, tax year, sources, lines with a confidence tag, and accounts keyed by four-digit code (repo: tax-maps/1120s-2026.json#L1-L8). The 1120-S numbers were checked against the 2025 form (repo: tax-maps/1120s-2026.json#L1-L8); the Schedule C numbers against the 2026 form (repo: tax-maps/schedule-c-2026.json#L1-L8). Yearly figures sit in `tax-maps/years/`: the 2026 1099 threshold is 2000 (repo: tax-maps/years/2026.json#L1-L7).

Account 5630 (employer payroll taxes) on the S corporation chart maps to `1120S-NONE`: no irs.gov text checked so far names a Form 1120-S line for it (repo: docs/tax-facts.md#L55-L55).

## Code

`JsonTaxMapCatalog` finds a map by chart and year and reads the 1099 threshold (repo: OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs#L11-L30). `GetActiveTaxMap` picks the map named by the book settings (repo: OfflineCPA/src/Application/Charts/GetActiveTaxMap.cs#L6-L11). `TaxMapValidator` returns one message per problem in a file (repo: OfflineCPA/src/Infrastructure/TaxMaps/TaxMapValidator.cs#L17-L67). `MileageLogEntry` requires a purpose, and miles that fit between the odometer readings (repo: OfflineCPA/src/Domain/Entities/MileageLogEntry.cs#L17-L29). No route or screen uses the mileage log yet.

Books seeded before this change have no book settings row until setup records the chart and year (prompt 10); today the seeder writes the row when it runs (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L95).

## Checks and packaging

The catalog reads the maps from `tax-maps` under `ContentFolder.Root`, so the desktop exe, which has no loose folders, unpacks them from inside itself (repo: OfflineCPA/src/Infrastructure/Services/ServicesModule.cs#L13) (repo: OfflineCPA/src/Infrastructure/Services/ContentFolder.cs#L1-L11). CI runs the schema check as its own step (repo: .github/workflows/ci.yml#L20-L21). The container build reads the repo-root maps through a second build context (repo: OfflineCPA/docker-compose.yml#L24-L25) (repo: OfflineCPA/src/Backend/Dockerfile#L9).

## Schedule C mapping report (BG-136)

A new report kind `ScheduleCMap` answers `GET /api/reports/schedule-c-map`: one row per income or expense account with activity — the account, the tax line it feeds, what was Recorded and the Deductible share (meals at 50%, IRS Pub 463, Schedule C line 24b) — then a total per line, with accounts still not on a line named apart so the totals never pass for the profit and loss (repo: OfflineCPA/src/Application/Reports/ReportModels.cs#L10-L10) (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L163-L163) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L293-L345). The mockup is `docs/mockups/schedule-c-map.html` (repo: docs/mockups/schedule-c-map.html#L1-L5); the screen waits for the owner's OK. `ScheduleCMapTests` holds the rows, the meals share and the unmapped accounts (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ScheduleCMapTests.cs#L16-L20).

## Change it safely

For a new year, add a map file per chart with the new `taxYear` and a file in `years/`. No code changes. Keep each account code in the seed and the map pointing at the same line. See [[charts-of-accounts]].

## 1510 Accumulated Depreciation

The 1120-S map gives 1510 the `1120S-NONE` line, so the chart test passes and the CPA packet shows no line for it until a source names one (repo: tax-maps/1120s-2026.json#L46-L48). Account 5630 stays unmapped for the same reason.