# ADR 0012: One migration source

- Status: Accepted
- Date: 2026-12-23

## Context
SQLite stays the default store (ADR 0006). Postgres remains the optional adapter. Entity Framework already has one folder the Postgres migrator reads, `OfflineCPA/src/Infrastructure/Migrations`. A second folder, `OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations`, holds the history already applied to encrypted books files. Those ids differ on purpose: the files on disk already recorded the SQLite set.

## Decision
- SQLite stays the default store.
- Every migration written for new work exists in both folders, `OfflineCPA/src/Infrastructure/Migrations` and `OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations`, with the same name after the timestamp. The ids still differ.
- Postgres scripts come from the EF folder's migrator. Do not add a second SQL tree.
- UseSqlite and UseNpgsql, pointed at the EF folder, list the same migration ids. No live server is required to check the list.
- A third directory named Migrations under `OfflineCPA/src` fails the guard test. The SQLite folder stays until a later move that can rewrite applied books without losing them. This change does not do that move.

## Consequences
- A schema change is written twice, once per store. That is a chore, and it is the price of books that open.
- The reason: the encrypted store migrates through `SqliteOfflineCPADbContext`, and EF only picks up migrations marked for that context. Those live in the SQLite folder. A migration written only in the EF folder never reaches the books of anyone on Windows.
- The guard test `OfflineCPA/tests/TrueBalance.Tests/Data/OneMigrationSourceTests.cs` checks the pairs in both directions. The upgrade test `OfflineCPA/tests/TrueBalance.Tests/Sqlite/V125UpgradeTests.cs` opens v1.2.5 books and looks for every column this build reads.

## Amendments
- 2026-12-28 (TD-097): the first version called the EF folder the only source for new work and froze the SQLite folder. With HouseholdBooks present only in the EF folder, the upgrade test found the `BookLinks` table missing from v1.2.5 books, so the pair rule replaced the freeze.
