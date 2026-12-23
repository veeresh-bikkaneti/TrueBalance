# ADR 0012: One migration source

- Status: Accepted
- Date: 2026-12-23

## Context
SQLite stays the default store (ADR 0006). Postgres remains the optional adapter. Entity Framework already has one folder the Postgres migrator reads, `OfflineCPA/src/Infrastructure/Migrations`. A second folder, `OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations`, holds the history already applied to encrypted books files. Those ids differ on purpose: the files on disk already recorded the SQLite set.

## Decision
- SQLite stays the default store.
- `OfflineCPA/src/Infrastructure/Migrations` is the only migration source for new work.
- Postgres scripts come from that migrator. Do not add a second SQL tree.
- UseSqlite and UseNpgsql, pointed at that assembly, list the same migration ids. No live server is required to check the list.
- A new directory named Migrations under `OfflineCPA/src` fails the guard test. The existing SQLite history folder stays until a later move that can rewrite applied books without losing them. This change does not do that move.

## Consequences
- A schema change is written once, in the EF folder, and Postgres gets its script from that migrator.
- The SQLite history folder is not a second source of new migrations. Deleting it here would make existing books look unmigrated.
- The guard test lives at `OfflineCPA/tests/TrueBalance.Tests/Data/OneMigrationSourceTests.cs`.
