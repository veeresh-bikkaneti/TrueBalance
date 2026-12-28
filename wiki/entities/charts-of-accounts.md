---
checked:
  OfflineCPA/src/Infrastructure/Seed/household.json: 603fc448b8da598e21a8e99942e64fe4013f49e1
  OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs: ba552e818f292f4cf2867b80487ebb5c52a7fda9
  OfflineCPA/src/Domain/Enums/AccountKind.cs: 63e822ebcb6113d42f716a7c5c2a6bf6d17f5a76
  OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json: a45385ac0be2a1b9605abfaa3756cfb4ad3956ed
  OfflineCPA/src/Infrastructure/Services/ContentFolder.cs: 8d823d76c69acb2e4f38ee8ea74c80c1091cb137
  OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs: 2de39ce5dc36fd64ec61ae57f9acc2a27d4a0141
  OfflineCPA/src/Infrastructure/Data/Sqlite/SqliteBooksMigrator.cs: 50156483e1c36ea94e29d2f4287a16f70a0825a5
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 8a351de64725b58cff525a71018ef6916fcc4aaf
  OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs: 73c8679955c7953ec8f2b6c2473566598b420ee5
  OfflineCPA/src/Application/Charts/GetBookSettings.cs: 97a0741208df2fb6ed160a8da94784ace788fb5c
  OfflineCPA/src/Infrastructure/Services/ServicesModule.cs: 410217432b6871b0d41edb2b43e9a2b63aa5d98f
  OfflineCPA/src/Application/Charts/BookKinds.cs: bcc3b91c94fc1b327712832abe151d0d6fac275d
  OfflineCPA/src/Infrastructure/Data/EfChartAccountCounter.cs: f256cd2e5d686c64ef4f4b81ec06c9512c0ab02f
  OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs: 13d82ad08591c0bb21e0e5c713947f8b1d0a8db5
  OfflineCPA/tests/TrueBalance.Tests/TaxLineTests.cs: 2456449fa97e03033f218a6fc9da93306388957d
  OfflineCPA/tests/TrueBalance.Tests/ChartSeedTests.cs: bf0a63e48dcb6be30dcdf29d008cc788d9898f50
  OfflineCPA/tests/TrueBalance.Tests/Charts/BookSettingsTests.cs: a90f2be4e91f78688bfb4ab1018727595d76ba75
  OfflineCPA/src/Domain/Entities/Account.cs: 84f47caca3b2f73d24467ce1023cd3f96e367e13
  OfflineCPA/frontend/src/features/ledger/format.ts: 72e29af7ff54ca74230d02e67ffc441bb91927ee
  OfflineCPA/src/Infrastructure/Seed/s-corporation.json: b6d30c235e5dfcd92b3faa498535a31e2e641258
  OfflineCPA/src/Application/Reports/BuildReport.cs: 63fbf0db7bfa682f2ec6326eda174cfd74c95c3b
  OfflineCPA/src/Application/Ledger/AccountKinds.cs: b37c6bafe0879cd409d4ada392a6efd85205a4e8
  OfflineCPA/src/Infrastructure/Data/EfChartStore.cs: b9e359fe67fe252c813d39aa84d5fc819dc4fac8
---
# Charts of accounts

Three seed files ship with the app: `household.json`, `sole-proprietor.json`, and `s-corporation.json`. Each file has `kind`, `displayName`, and an `accounts` array of code, name, type, tax line ID, an optional meals flag, and an optional description; balance-sheet accounts in the sole-proprietor and S corporation charts also carry an explicit account kind from `AccountKind` (repo: OfflineCPA/src/Infrastructure/Seed/household.json#L1-L5) (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L14) (repo: OfflineCPA/src/Domain/Enums/AccountKind.cs#L1-L17) (repo: OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json#L1-L52).

## Seeder and route

`JsonChartOfAccountsSeeder` loads `Seed/<kind>.json` from `ContentFolder.Root`, which is the program folder by default and, in the desktop app, the folder where the exe unpacked its embedded copy at start (repo: OfflineCPA/src/Infrastructure/Services/ContentFolder.cs#L1-L11) with a case-insensitive JSON reader (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L31-L43). `SeedAsync` takes the tax year from the book settings. For a new set of books it takes the year given, which must have a map, or the newest map when none is given. It refuses a year with no map, and a second year for books already set up, before anything is written. It skips codes that already exist, refuses a line ID that the map does not have and an account kind that is not in `AccountKind`, and writes the book settings once (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L2-L179). Account codes are unique in the database (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L34-L39).

When book settings already exist, the next open adds seed codes that are missing and does not rewrite an account row or a posted entry. SQLite does that after migrate, and skips it when there are no settings yet (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/SqliteBooksMigrator.cs#L45-L51). Postgres does the same just after its startup migrate (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L235-L251).

`POST /api/books/setup` takes an optional `taxYear` and an optional `businessName`. It rejects an unknown kind, a year with no map, and a name over 120 characters, with a 400 in plain words that changes nothing and never repeats the name back. Otherwise it returns the kind plus `accountsAdded` and saves the name on the one settings row, which the summary reads back as `businessName` (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L1-L93) (repo: OfflineCPA/src/Application/Charts/GetBookSettings.cs#L7-L9). The seeder is registered as `IChartOfAccountsSeeder` (repo: OfflineCPA/src/Infrastructure/Services/ServicesModule.cs#L1-L17).

## Settings read and the tax year

`GET /api/books/settings` returns the kinds on offer, each with its plain-words label and description, the tax years its chart has a map for, and the current books or `null` before setup (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L1-L42). `GetBookSettings` builds that body. The kind copy lives in `BookKinds`, including the tax-form label each kind maps to (repo: OfflineCPA/src/Application/Charts/GetBookSettings.cs#L1-L45) (repo: OfflineCPA/src/Application/Charts/BookKinds.cs#L1-L17). The account count comes from `IChartAccountCounter`, built on the accounts table (repo: OfflineCPA/src/Infrastructure/Data/EfChartAccountCounter.cs#L1-L10). The tax years per chart come from `ITaxMapCatalog.YearsFor` (repo: OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs#L1-L72).

Open question [Inferred]: the Household kind copy says "No tax-form map", but the household chart has a 2026 map (repo: OfflineCPA/tests/TrueBalance.Tests/TaxLineTests.cs#L13-L30). The copy and the data disagree until someone decides which is right.

## Tests

`ChartSeedTests` checks that each seed file exists, codes are unique, types parse, and every account has a line ID (repo: OfflineCPA/tests/TrueBalance.Tests/ChartSeedTests.cs#L7-L58). `BookSettingsTests` covers the settings read before and after setup, a year with no map, the latest year by default, and a second year refused after setup (repo: OfflineCPA/tests/TrueBalance.Tests/Charts/BookSettingsTests.cs#L1-L86).

## Change it safely

Sole proprietor and S corporation books both carry the payroll withholding accounts 2210 to 2250 (repo: OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json#L1-L52). The sole-proprietor chart also seeds 4100 Other Income, a Revenue account mapped to Schedule C line 6 (repo: OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json#L1-L52). Its balance-sheet accounts carry explicit kinds — 1000 bank, 1500 fixed asset, 1510 accumulated depreciation, 2000 payable, 2300 credit card, 2210–2250 payroll liability, 3200 owner draws, 3300 owner contributions; 3000 Owner Equity and user-added accounts have no kind and read as not sure (repo: OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json#L1-L52) (repo: OfflineCPA/src/Domain/Entities/Account.cs#L15-L15). The journal templates resolve codes per chart and are hidden where a chart has no right account, including all of them on household books (repo: OfflineCPA/frontend/src/features/ledger/format.ts#L59-L106).

Both business charts seed `1200 Inventory` (TD-042) and `2260 Sales Tax Payable`, kind `salesTaxPayable`, for tax imposed on the buyer (TD-041); tax imposed on the seller stays in sales and is deducted on line 23. The S corporation chart also has a movable `2300 Credit Card Payable`, leaves `1300 Loans to Shareholders` with no kind, and has `6300 Meals (50% Deductible)` and `6400 Travel` on line 20 (repo: OfflineCPA/src/Infrastructure/Seed/s-corporation.json#L1-L41).

Add an account in the JSON file and extend `ChartSeedTests` if the shape changes. Do not rename a code that may already be stored; the seeder will skip it and leave the old row. A new kind needs a file, a name in the `Kinds` array, and a test. `TaxLineId` and `IsMeals` are properties on `Account` (repo: OfflineCPA/src/Domain/Entities/Account.cs#L15-L18). A later open, or a restore, adds codes that are missing, except where an account already has that name. On an account still under its seeded name it also fills a `1120S-NONE` line the seed has since chosen, and on S corporation books a missing kind; a line or kind a person set stays. An account marked `movable` takes the next free code if a person's own account holds its code. A customer refund posts to account 4900, Sales Returns and Allowances. See [[tax-maps]] and [[data-and-migrations]].

## S corporation fixed assets

The s-corporation seed carries `1510 Accumulated Depreciation`, a contra asset, so the depreciation template has both accounts it needs (repo: OfflineCPA/src/Infrastructure/Seed/s-corporation.json#L1-L38). The owner contribution and depreciation templates now exist for the s-corporation chart as well as the sole-proprietor one (repo: OfflineCPA/frontend/src/features/ledger/format.ts#L81-L111). Account 5630 maps to 1120-S line 12 [Inferred] (BG-125).

## Starting balances (TD-087)
Sole-proprietor `3000 Owner Equity` carries `"kind": "startingBalances"` in the seed, and `AccountKind.StartingBalances` is appended after `NotSure` on purpose because the kind is stored as its ordinal (repo: OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json#L7-L7) (repo: OfflineCPA/src/Domain/Enums/AccountKind.cs#L1-L26). The Schedule C left-out list labels it "Starting balances you entered - not income", apart from the not-sure catch-all (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L581-L591).

## Meals and taken codes (TD-108)

An expense account a person added can be set to the `meals` kind on the ledger screen, which turns its 50% meals flag on; `notSure` turns it off (repo: OfflineCPA/src/Application/Ledger/AccountKinds.cs#L27-L27) (repo: OfflineCPA/src/Infrastructure/Data/EfChartStore.cs#L22-L22).

The `1200` Inventory and `2260` Sales Tax Payable seeds are movable, so a person's own account on either code leaves the built-in one on the next free code (repo: OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json#L26-L26) (repo: OfflineCPA/src/Infrastructure/Seed/sole-proprietor.json#L34-L34).
