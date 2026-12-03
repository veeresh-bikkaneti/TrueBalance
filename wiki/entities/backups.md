---
checked:
  OfflineCPA/src/Infrastructure/Backups/BackupFormat.cs: 9bead199f682e07e3a3dff1f1c9c0bdb5c5444bd
  OfflineCPA/src/Infrastructure/Backups/BackupBundleIO.cs: baf450540e1d6fb25c21d40df13104c61e3c9c97
  OfflineCPA/src/Infrastructure/Backups/BackupEntries.cs: a78b27059b7a66c8d024392aa867fdb937b25f41
  OfflineCPA/src/Infrastructure/Backups/SqliteBackupSnapshot.cs: c18f987b55190b022756f24b2b7bdcbe9bfe24f1
  OfflineCPA/src/Infrastructure/Backups/DataFolderSwap.cs: 57d8e1f4fcdba48f9aa55e1ca5bbed2d995cefac
  OfflineCPA/src/Infrastructure/Backups/BackupIndexStore.cs: cceecab5d288f5d3aa49c005b61cf2a8e31eabbb
  OfflineCPA/src/Application/Backups/MakeBackup.cs: 161d0f0fe539b48ca843f541dcf821c94b2ff0b0
  OfflineCPA/src/Application/Backups/OpenRestore.cs: 260ce9684f795c3abd19609c63a6fee70e869d5e
  OfflineCPA/src/Application/Backups/ConfirmRestore.cs: b567cc44f6e15eb3c912de334a3bcd0efc4a27de
  OfflineCPA/src/Application/Backups/FolderRules.cs: d59fc5bd7f7fcccb40189c9ec07c37e666389910
  OfflineCPA/src/Application/Backups/ListAndCheckBackups.cs: 7e60b44df0597b16b042bca560d459a4db5c2461
  OfflineCPA/src/Application/Backups/BackupStatus.cs: f0f3df20d40d159c90e435668380da093f144505
  OfflineCPA/src/Application/Backups/ReminderIcs.cs: 69005ebd4a4ccfc8d1e258add34920e698f19548
  OfflineCPA/src/Application/Backups/RemovedEntriesCsv.cs: c18ea0d2e33073521e28e8f37c856745dc811551
  OfflineCPA/src/Backend/Endpoints/BackupEndpoints.cs: 749f4d9d265a1ef0d225dcd0831e184b8f939153
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 665bd731432a20ced6b326b434a8c548e65b7d43
  OfflineCPA/src/Domain/Entities/BookSettings.cs: 727c3cb0248fab78af9ef99cbd60cb267060b663
  OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs: 1c5a6e487b7ebceea2f3731b9c6a973ed8f160fa
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerActionPinningTests.cs: 643ebbc55939cfcadd4663b8e4dea5aed15b8973
  OfflineCPA/tests/TrueBalance.Tests/Backups/BackupArchitectureTests.cs: ba148b0eb4d49a8aaf620d7ef1f7c75380e46f9a
  OfflineCPA/tests/TrueBalance.Tests/Backups/BackupBundleTests.cs: b7e6697cd122facc80f1880efd494b861b98d402
  OfflineCPA/tests/TrueBalance.Tests/Backups/BackupFlowTests.cs: 43d39dee48754f14e5fffd333aa04ab31eb98db0
  OfflineCPA/tests/TrueBalance.Tests/Backups/RestoreTests.cs: b19a99742ada0389b617fa5fd92ac5391e64fc6e
  OfflineCPA/frontend/src/features/settings/BackupsTab.tsx: 4ad5354622ba79d362ff6f69335dc91cc1381e5e
  OfflineCPA/frontend/src/features/settings/RestoreFlow.tsx: bcbd0034b8bca5f77f7a6c5c7e067f33eafd04d0
  OfflineCPA/frontend/src/features/home/Home.tsx: cad80cbc23f8bc591b35ca6015c77cad261fcf4d
---
# Backups

Encrypted backup and restore for the local (SQLite) books. One `.tbbackup` file in a user-chosen local folder holds the encrypted books database snapshot, the books key seal, `vault.json`, the fingerprint key and every sealed document (repo: OfflineCPA/src/Application/Backups/MakeBackup.cs#L100-L118). No route or adapter in the feature opens a socket or takes `HttpClient`, `INetworkGate` or an AI dependency; `BackupArchitectureTests` fails if any backup type references them (repo: OfflineCPA/tests/TrueBalance.Tests/Backups/BackupArchitectureTests.cs#L1-L80). With a server (Postgres) database every route refuses with the server's-own-tools message (repo: OfflineCPA/src/Backend/Endpoints/BackupEndpoints.cs#L126-L137). See [[uploads]] for the vault whose key seals the bundle, and [[data-and-migrations]] for the schema id in the header.

## Bundle format

Version 1: a small plain header (magic, format version, latest schema migration id, made-at UTC, app version, HKDF salt, the vault's key-slot block) followed by fixed-size 1 MiB AES-256-GCM chunks (repo: OfflineCPA/src/Infrastructure/Backups/BackupFormat.cs#L14-L62). The per-backup key is HKDF-SHA256 over the vault data key with a fresh random 32-byte salt per backup, so no two backups share a key (repo: OfflineCPA/src/Infrastructure/Backups/BackupFormat.cs#L40-L42). Each chunk's 12-byte nonce is a big-endian counter and its associated data carries the whole-header hash, the chunk index and a last-chunk flag, so a reordered, cut or appended file fails; the last chunk is an empty sentinel (repo: OfflineCPA/src/Infrastructure/Backups/BackupBundleIO.cs#L118-L160) (repo: OfflineCPA/src/Infrastructure/Backups/BackupFormat.cs#L126-L147). The writer goes through a temporary name, write-through, a flush to the device, then a rename, and verifies the finished file afresh; a failed check deletes the file (repo: OfflineCPA/src/Infrastructure/Backups/BackupBundleIO.cs#L27-L99). Entry names come from a fixed allow list; extraction writes only into a staging folder with a cap on count and size, and `..`/absolute/link names are refused (repo: OfflineCPA/src/Infrastructure/Backups/BackupEntries.cs) (repo: OfflineCPA/src/Infrastructure/Backups/BackupBundleIO.cs#L280-L330).

## Making, listing, checking

`POST /api/backups` writes `TrueBalance-YYYY-MM-DD-HHMM.tbbackup` into the saved folder; the database goes in as a consistent online-backup snapshot keyed with the books key, so a backup made while entries are posted still balances (repo: OfflineCPA/src/Infrastructure/Backups/SqliteBackupSnapshot.cs#L20-L75). `GET /api/backups` lists `.tbbackup` files in the folder and in `safety-copies/` with made-at, size, "entries up to" from a small local index, and a check pill: Checked, Damaged or Not checked (repo: OfflineCPA/src/Application/Backups/ListAndCheckBackups.cs#L12-L58) (repo: OfflineCPA/src/Infrastructure/Backups/BackupIndexStore.cs#L1-L78). `POST /api/backups/check` re-verifies from the drive with a fresh handle (repo: OfflineCPA/src/Application/Backups/ListAndCheckBackups.cs#L61-L89). The folder is set with `PUT /api/backups/folder`; network paths, the data folder itself, missing and read-only folders are refused (repo: OfflineCPA/src/Application/Backups/FolderRules.cs#L8-L38). Last backup time, reminder days (7/14/30/Never), the snooze and the second-copy tip live in `BookSettings` (repo: OfflineCPA/src/Domain/Entities/BookSettings.cs#L13-L26), added by the `BackupSettings` migration. `GET /api/backups/reminder.ics` returns one RFC 5545 VCALENDAR/VEVENT with a stable UID, all-day DTSTART, an RRULE matching the setting and a VALARM, holding no business data, and is refused while the setting is Never (repo: OfflineCPA/src/Application/Backups/ReminderIcs.cs#L1-L97). Home shows "No backup for N days" once the reminder is due, and "You locked <period>…" after a period lock until the next backup (repo: OfflineCPA/src/Application/Backups/BackupStatus.cs#L24-L80).

## Restore

Step 1, `POST /api/backups/restore/open`, opens a listed file with the passphrase or recovery code from the backup day (the backup's own key-slot block, via `EncryptedFileVault.OpenKeySlots`, repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L490-L520), verifies the whole file before extracting, stages it inside the data folder, brings an older schema up to date on the staged copy only, and returns a short-lived restore id plus both summaries and the compare (repo: OfflineCPA/src/Application/Backups/OpenRestore.cs#L24-L130). Step 2, `POST /api/backups/restore/{id}/confirm`, requires the typed word RESTORE plus an optional masked reason: it writes a verified safety copy into `safety-copies/` first, checks free space, closes database connections, swaps the staged files in by rename, re-checks that trial balance and document count match, writes the `BackupRestored` audit row into the restored books, then locks the books; any failure rolls the old files back (repo: OfflineCPA/src/Application/Backups/ConfirmRestore.cs#L24-L118) (repo: OfflineCPA/src/Infrastructure/Backups/DataFolderSwap.cs#L14-L120). `GET /api/backups/restore/{id}/removed-entries.csv` saves the entries a restore would remove, formula-safe and masked (repo: OfflineCPA/src/Application/Backups/RemovedEntriesCsv.cs#L1-L54). Every backup, restore and failed open appends one audit row (`BackupMade` 9, `BackupRestored` 10, `BackupOpenFailed` 11, pinned) with no path, file name or secret (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L14-L16) (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerActionPinningTests.cs#L29-L31).

## Tests

Round trip, every tamper case (bit flip, cut, swap, append, header change, swapped slot block), key separation, folder rules, reminder timing, passphrase-change behavior, free-space refusal, schema bring-up and rollback-leaves-books-byte-identical are covered in `OfflineCPA/tests/TrueBalance.Tests/Backups/` (repo: OfflineCPA/tests/TrueBalance.Tests/Backups/BackupBundleTests.cs#L1-L255) (repo: OfflineCPA/tests/TrueBalance.Tests/Backups/BackupFlowTests.cs#L1-L277) (repo: OfflineCPA/tests/TrueBalance.Tests/Backups/RestoreTests.cs#L1-L288). The UI is Settings > Backups with the three restore steps, plus the Home reminder banner (repo: OfflineCPA/frontend/src/features/settings/BackupsTab.tsx#L1-L272) (repo: OfflineCPA/frontend/src/features/settings/RestoreFlow.tsx#L1-L269) (repo: OfflineCPA/frontend/src/features/home/Home.tsx#L1-L67).
