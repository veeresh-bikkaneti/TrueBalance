---
checked:
  OfflineCPA/src/Infrastructure/Seed/household.json: 603fc448b8da598e21a8e99942e64fe4013f49e1
  OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs: c69366b8fc91f6a62ecd2756661e13b9c9efa988
  OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs: 0f4404fac5e0663d4c1719b861d255d2ccf3c311
  OfflineCPA/src/Backend/Program.cs: a7fe4b7c3d07865d059ce2f1246e95e702a071f8
  OfflineCPA/tests/TrueBalance.Tests/ChartSeedTests.cs: b7688286f2722f0bcad02c6a22c5e4ad1fc918af
  OfflineCPA/src/Domain/Entities/Account.cs: 5b21ac6013a9220715e09ff0d27c2f1d48372295
  OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs: 1e88ed39847e7e18cd94ce73b0b63cad7c1bbedf
  OfflineCPA/tests/TrueBalance.Tests/TaxLineTests.cs: 2456449fa97e03033f218a6fc9da93306388957d
  OfflineCPA/src/Application/Charts/GetBookSettings.cs: f027f03b526adffd323bf2ba4574be70d02e97f5
  OfflineCPA/src/Application/Charts/BookKinds.cs: bcc3b91c94fc1b327712832abe151d0d6fac275d
  OfflineCPA/src/Infrastructure/Data/EfChartAccountCounter.cs: f256cd2e5d686c64ef4f4b81ec06c9512c0ab02f
  OfflineCPA/src/Infrastructure/Services/ServicesModule.cs: 28c215ff50ab4d64adc8cd3e4ea0299f0844a0e0
  OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs: 55a1fadb40d28ee0c156bbb2068bb13aa47c16f9
  OfflineCPA/tests/TrueBalance.Tests/Charts/BookSettingsTests.cs: a90f2be4e91f78688bfb4ab1018727595d76ba75
---
# Charts of accounts

Three seed files ship with the app: `household.json`, `sole-proprietor.json`, and `s-corporation.json`. Each file has `kind`, `displayName`, and an `accounts` array of code, name, type, tax line ID, an optional meals flag, and an optional description (repo: OfflineCPA/src/Infrastructure/Seed/household.json#L1-L5) (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L13).

## Seeder and route

`JsonChartOfAccountsSeeder` loads `Seed/<kind>.json` from the app base directory with a case-insensitive JSON reader (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L30-L42). `SeedAsync` takes the tax year from the book settings. For a new set of books it takes the year given, which must have a map, or the newest map when none is given. It refuses a year with no map, and a second year for books already set up, before anything is written. It skips codes that already exist, refuses a line ID that the map does not have, and writes the book settings once (repo: OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs#L1-L148). Account codes are unique in the database (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L31-L36).

`POST /api/books/setup` takes an optional `taxYear`. It rejects an unknown kind, and a year with no map, with a 400 in plain words that changes nothing. Otherwise it returns the kind plus `accountsAdded` (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L1-L42). The seeder is registered as `IChartOfAccountsSeeder` (repo: OfflineCPA/src/Infrastructure/Services/ServicesModule.cs#L1-L20).

## Settings read and the tax year

`GET /api/books/settings` returns the kinds on offer, each with its plain-words label and description, the tax years its chart has a map for, and the current books or `null` before setup (repo: OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs#L1-L42). `GetBookSettings` builds that body. The kind copy lives in `BookKinds`, including the tax-form label each kind maps to (repo: OfflineCPA/src/Application/Charts/GetBookSettings.cs#L1-L45) (repo: OfflineCPA/src/Application/Charts/BookKinds.cs#L1-L17). The account count comes from `IChartAccountCounter`, built on the accounts table (repo: OfflineCPA/src/Infrastructure/Data/EfChartAccountCounter.cs#L1-L10). The tax years per chart come from `ITaxMapCatalog.YearsFor` (repo: OfflineCPA/src/Infrastructure/TaxMaps/JsonTaxMapCatalog.cs#L1-L55).

Open question [Inferred]: the Household kind copy says "No tax-form map", but the household chart has a 2026 map (repo: OfflineCPA/tests/TrueBalance.Tests/TaxLineTests.cs#L13-L30). The copy and the data disagree until someone decides which is right.

## Tests

`ChartSeedTests` checks that each seed file exists, codes are unique, types parse, and every account has a line ID (repo: OfflineCPA/tests/TrueBalance.Tests/ChartSeedTests.cs#L7-L58). `BookSettingsTests` covers the settings read before and after setup, a year with no map, the latest year by default, and a second year refused after setup (repo: OfflineCPA/tests/TrueBalance.Tests/Charts/BookSettingsTests.cs#L1-L86).

## Change it safely

Add an account in the JSON file and extend `ChartSeedTests` if the shape changes. Do not rename a code that may already be stored; the seeder will skip it and leave the old row. A new kind needs a file, a name in the `Kinds` array, and a test. `TaxLineId` and `IsMeals` are properties on `Account` (repo: OfflineCPA/src/Domain/Entities/Account.cs#L15-L18). Books seeded before this change keep their accounts as they are: sole-proprietor accounts stay without a line. A customer refund posts to account 4900, Sales Returns and Allowances. See [[tax-maps]] and [[data-and-migrations]].
