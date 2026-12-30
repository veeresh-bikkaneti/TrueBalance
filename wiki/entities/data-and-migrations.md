---
checked:
  OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs: f648f3de27a55c046f1b7eb8bf4314a54e7e09c5
  docs/adr/0006-encrypted-sqlite-default-store.md: 43c41603a5cda401188f64be90788310c09f9ca8
  docs/adr/0012-one-migration-source.md: d9c94b178053e428e7239f43365bd683fc2bcff7
  OfflineCPA/tests/TrueBalance.Tests/Data/OneMigrationSourceTests.cs: 47cf39eeea50790ac8fa95e28a3a7692bfb0c99c
  OfflineCPA/tests/TrueBalance.Tests/Sqlite/V125UpgradeTests.cs: 45b3ebe6848f89c4c4e8f8b0869f6e5eece5d14a
  OfflineCPA/tests/TrueBalance.Tests/Sqlite/BooksHeaderBytesTests.cs: 283d4f71d2832f272485c2e93a08a9e6abcfdc04
  OfflineCPA/src/Infrastructure/Migrations/20261218014308_BusinessName.cs: 590486c8d99c27886550c2f5cb5da054ad36f888
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261218014314_BusinessName.cs: 6b2806f4739167ae26220d23e506884f2238b5bc
  OfflineCPA/src/Infrastructure/Migrations/20261219025223_AccountKind.cs: 1a1c74154a4da393a092f3e57f30028e0f1c1277
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261219025230_AccountKind.cs: 633b58b3da58aa7dfedc8295d8ac0c42cffdfaf1
  OfflineCPA/src/Infrastructure/Migrations/20261124120000_InitialCreate.cs: eb9d9a85324ec58feec91a70cb926d375c48342b
  OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs: e9a88657b2bea914a76921239982eba4df689c19
  OfflineCPA/src/Infrastructure/Migrations/20261127135749_CardBalanceAndDiscard.cs: f722d2f1aa50070d35441554477d14bcda624505
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs: 56ded103bc0ef0405f3b52da6a5636253344281e
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 8a351de64725b58cff525a71018ef6916fcc4aaf
  OfflineCPA/src/Infrastructure/Migrations/20261127054233_StatementImport.cs: b1a5dc047d31c5c85b864e2fddc5f23f3cf8d2c4
  OfflineCPA/src/Infrastructure/Data/ImportConfigurations.cs: dcab12a9e4ec604cd77ac8fa57b7892344848e0d
  OfflineCPA/src/Infrastructure/Migrations/20261203023143_PaperTemplates.cs: 90f27f8d1d235e945f7215cc4a6d67c95d147e80
  OfflineCPA/src/Infrastructure/Migrations/20261203124912_TripsAndExpenses.cs: dc14c58c005df8fd658bc2b81872053f6b43efa9
  OfflineCPA/src/Infrastructure/Migrations/20261202140407_Vendors.cs: c450984054e681bdd8bc27c348be7cd0d5ac91e8
  OfflineCPA/src/Infrastructure/Migrations/20261203175819_Release2.cs: 72d405f7f903a9cbd1bed424f3de7aabe4d26af8
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261203175831_Release2.cs: 85296f733f2be8d5070a2f733f1b1003d4c46f9f
  OfflineCPA/src/Infrastructure/Migrations/20261127185050_TaxLineIds.cs: 02788d132741c47b24d2ac28336dfd1dfb4ff246
  OfflineCPA/src/Infrastructure/Migrations/20261203190359_BackupSettings.cs: 3b4235d2e2a4d096407ce4459992ad2d92ca5f87
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261203190404_BackupSettings.cs: 3a72271cad1f717bc8d4c306738bb24016d79068
  docs/ledger.md: 51282d21d02c112e038c86c4ca368e27d437e53e
  OfflineCPA/src/Domain/Entities/BookSettings.cs: f8f1bf7d62b8ef47bb5079af47f2a7b8c389cc80
  OfflineCPA/src/Infrastructure/Migrations/20261220214403_PaperLeftOut.cs: 0764f9593a26c6ec453d724c05dc1caf9cb49010
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261220214421_PaperLeftOut.cs: d9e0fa8d5e5e38ca9f7d1fd833bfb2878faef35d
---
# Data and migrations

`OfflineCPADbContext` is the EF Core model. Sets are `Accounts`, `Transactions`, `JournalEntries`, `Periods`, `Postings`, `LedgerAuditRecords`, `BookSettings`, `MileageLog`, `Vendors`, and `VendorPayments` (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L6-L27). Account `Code` is required, max 50, and unique. Posting `Amount` is `numeric(18,2)`. Audit `EventType` is required, max 40 (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L39-L140). Domain event lists are ignored by EF (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L93) (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L115).

## Stores

Two stores can sit behind this model. With `ConnectionStrings:DefaultConnection` set, the host registers Postgres, as before. Without it, the host registers the encrypted SQLite store: one file opened with a books key, encrypted with SQLite3 Multiple Ciphers (repo: docs/adr/0006-encrypted-sqlite-default-store.md#L10-L18). The SQLite context `SqliteOfflineCPADbContext` has its own migrations folder, `OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations`, separate from the Postgres migrations below [Inferred — the SQLite store lands with the Windows app slice; see [[windows-app]]].

## Migrations

`BusinessName` adds the setup business name as one string column with an empty default, to both providers' migrations, so existing books open unchanged (repo: OfflineCPA/src/Infrastructure/Migrations/20261218014308_BusinessName.cs#L1-L29) (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261218014314_BusinessName.cs#L1-L29). `AccountKind` adds the nullable balance-sheet kind column on `Accounts` in both providers' migrations, so existing books open unchanged and every existing account reads as not sure (repo: OfflineCPA/src/Infrastructure/Migrations/20261219025223_AccountKind.cs#L1-L28) (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261219025230_AccountKind.cs#L1-L28). `InitialCreate` is the migration class in `20261124120000_InitialCreate.cs` (repo: OfflineCPA/src/Infrastructure/Migrations/20261124120000_InitialCreate.cs#L9). `LedgerCore` drops the old line-level `JournalEntries` table and creates `LedgerAuditRecords`, `Periods`, `JournalEntries`, and `Postings` (repo: OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs#L27-L88). It then adds three triggers: postings of a non-draft entry cannot be changed or deleted, a non-draft header freezes date, memo, and period, and audit rows reject update and delete (repo: OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs#L137-L205).

`CardBalanceAndDiscard` only adds columns: the balance meaning on a bank profile (0 is `FromAccountType`, so old profiles keep working) and the reset count and time on an import batch (repo: OfflineCPA/src/Infrastructure/Migrations/20261127135749_CardBalanceAndDiscard.cs#L12-L31).

`Ledger_model_matches_the_snapshot` asserts `HasPendingModelChanges()` is false. The comment says it does not open a database (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs#L133-L142). Server mode calls `Database.Migrate()` at startup only when the Postgres store is registered, then adds missing chart accounts when book settings already exist; with no connection string the encrypted SQLite store migrates when the books first open, so a created, locked vault does not stop the host from starting (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L235-L251).

`StatementImport` adds the tables for import batches, staged rows, and CSV mapping profiles (repo: OfflineCPA/src/Infrastructure/Migrations/20261127054233_StatementImport.cs#L1-L20); their EF configuration lives in its own file (repo: OfflineCPA/src/Infrastructure/Data/ImportConfigurations.cs#L1-L36). See [[statement-import]]. `PaperTemplates` adds the `PaperTemplates` and `PaperRecords` tables, copies every `CsvMappingProfiles` row into a `statement` template (name from `BankName`, fields by header name), and drops the old profile table, in both stores (repo: OfflineCPA/src/Infrastructure/Migrations/20261203023143_PaperTemplates.cs#L80-L108). See [[paper-inbox]].

`TripsAndExpenses` adds `Destination`, `StartingPoint`, `Vehicle`, `SourcePaperId` and `IsPersonal` to the mileage log, and creates the `Expenses` table with `CreditAccountId`, in both stores (repo: OfflineCPA/src/Infrastructure/Migrations/20261203124912_TripsAndExpenses.cs#L1-L40). See [[trips-and-expenses]].

`Vendors` creates the vendor table: name, the 1099 flag, tax ID kind, last four, fingerprint, and the sealed tax ID. The fingerprint index is not unique (repo: OfflineCPA/src/Infrastructure/Migrations/20261202140407_Vendors.cs#L14-L35) (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L141-L149). `DropStoredTaxIds` later drops the fingerprint and sealed columns, and `PurgeStoredTaxIds` runs `VACUUM` (and, on SQLite, truncates the write-ahead log) outside a transaction.

`Release2` adds nullable `LockedAtUtc` to `Periods` and creates the `VendorPayments` link table with a unique index on `LedgerEntryId` and foreign keys to `Vendors` and `JournalEntries` (both restrict on delete), in both stores (repo: OfflineCPA/src/Infrastructure/Migrations/20261203175819_Release2.cs#L14-L55) (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261203175831_Release2.cs#L14-L55). See [[ledger]] and [[vendors]].

`TaxLineIds` adds `TaxLineId`, `IsMeals`, the mileage log table, and the book settings table. It copies each old tax line number to a 1120-S line ID, then drops `TaxFormLine` (repo: OfflineCPA/src/Infrastructure/Migrations/20261127185050_TaxLineIds.cs#L56-L79). `Down` restores the column; travel and meals come back as other deductions (repo: OfflineCPA/src/Infrastructure/Migrations/20261127185050_TaxLineIds.cs#L113-L139). See [[tax-maps]].

The migration keeps the meals flag: old value 21 sets `IsMeals`, and `Down` brings 21 back (repo: OfflineCPA/src/Infrastructure/Migrations/20261127185050_TaxLineIds.cs#L76) (repo: OfflineCPA/src/Infrastructure/Migrations/20261127185050_TaxLineIds.cs#L132).

`BackupSettings` adds the backup folder, last backup time, reminder days, snooze, tip and passphrase-change columns to `BookSettings`, in both stores (repo: OfflineCPA/src/Infrastructure/Migrations/20261203190359_BackupSettings.cs#L1-L40) (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261203190404_BackupSettings.cs#L1-L40). See [[backups]].

## Change it safely

Change the entity and `OnModelCreating` together, add a migration, and keep the snapshot green. Do not edit a migration that has already shipped; add another. Trigger text lives in `LedgerCore` and is not checked by CI against Postgres (repo: docs/ledger.md#L110-L116). See [[ledger]] and [[charts-of-accounts]].

## Accounting basis (Release 2)

`BookSettings.AccountingBasis` is a text column defaulting to `cash`, so the basis picked on the reports screen survives a restart (repo: OfflineCPA/src/Domain/Entities/BookSettings.cs#L16-L16).

## Payroll records

`PayrollRecords` and its owned `PayrollWithholdingLines` rows are added to both migration sets (repo: OfflineCPA/src/Infrastructure/Migrations, repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations), and a test proves both sets carry the migration.

## One migration source (TD-023)

ADR 0012 keeps SQLite as the default store. A new migration is written in both folders, `OfflineCPA/src/Infrastructure/Migrations` and `OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations`, with the same name after the timestamp (repo: docs/adr/0012-one-migration-source.md#L10-L16). The encrypted store only runs the second folder, so a migration missing there never reaches existing books. `OneMigrationSourceTests` allows exactly those two folders, compares the `UseSqlite` and `UseNpgsql` id lists, and checks the pairs in both directions; no live Postgres server is required (repo: OfflineCPA/tests/TrueBalance.Tests/Data/OneMigrationSourceTests.cs#L6-L62). `V125UpgradeTests` opens v1.2.5 books and looks for every column this build reads (repo: OfflineCPA/tests/TrueBalance.Tests/Sqlite/V125UpgradeTests.cs#L11-L52). ADR 0006 is unchanged.

## Books file header (TD-089)

A fresh books file does not start with the plaintext bytes of `SQLite format 3`. The measured header is `696793002C7D416ADCF9B66152F445AE`. The cipher stays the library default. `BooksHeaderBytesTests.The_books_file_does_not_start_with_the_plaintext_sqlite_header` holds that (repo: OfflineCPA/tests/TrueBalance.Tests/Sqlite/BooksHeaderBytesTests.cs#L15-L15). Vote: approach A.

## PaperLeftOut (v1.0.x)
`PaperLeftOut` adds `LeftOutOnPurpose` to `PaperRecords` as a non-null bool defaulting to false, in both migration sets, so existing books open with every paper still waiting (repo: OfflineCPA/src/Infrastructure/Migrations/20261220214403_PaperLeftOut.cs#L1-L35) (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261220214421_PaperLeftOut.cs#L1-L35). The same migration backfills account 3000's kind for existing books with one SQL statement, because the seeder never rewrites a stored row (repo: OfflineCPA/src/Infrastructure/Migrations/20261220214403_PaperLeftOut.cs#L14-L20).
