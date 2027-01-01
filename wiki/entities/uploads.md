---
checked:
  OfflineCPA/src/Application/Interfaces/IDocumentVault.cs: 8d3b7ddb7f73004bd41d40945ee4c05cac3b97ea
  OfflineCPA/src/Application/Uploads/StoredUpload.cs: d0f89183d09d583b499dbb4352993efda461b885
  OfflineCPA/src/Infrastructure/Vault/VaultModule.cs: 7aa8b0627d4d668f174506877f24f62d8bbdc862
  OfflineCPA/src/Application/Interfaces/IStatementImporter.cs: 511750d7c5bd04c9e7b888593db164744b4d3037
  OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs: 3a8f31f236935d5119882d4ba5ca4f55ceb1db18
  OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs: 0795cd99ec1ac9a5da9f52218a8e29cc3a389dfe
  OfflineCPA/src/Application/Uploads/IWrongTryThrottle.cs: 2c63c64b46e08ca15f438b5ce797db7212b9754f
  OfflineCPA/src/Infrastructure/Throttle/WrongTryThrottle.cs: 31e0b8223086a416ff4f1cdf9b23609ae94dd281
  OfflineCPA/src/Application/Interfaces/IVaultControl.cs: 83daf12baa20f304933391a4619819faea1867f6
  OfflineCPA/src/Application/Uploads/PurgeOriginals.cs: 902b8b2d8f19773a7b397c781e607c4bdc4390a7
  OfflineCPA/src/Infrastructure/Options/UploadOptions.cs: fc001e7133419e9f39b450e2ec17defc33b9f264
  OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs: b4c9125147aa46ce83d4482357f1310c0e86abca
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 8b01e1c80ae1f81e7425abf71724544d619903d4
  OfflineCPA/src/Backend/Services/LocalFileProcessorService.cs: 4b48ee96f772045df0ece9169dd7a97bffc62bbb
  OfflineCPA/tests/TrueBalance.Tests/Vault/VaultTests.cs: d057cc69313399720e85443f9a2801a09f751bc9
  OfflineCPA/tests/TrueBalance.Tests/Vault/VaultPassphraseTests.cs: fac2b528c223337673fa127df420b721ab3f2afb
  OfflineCPA/tests/TrueBalance.Tests/Vault/VaultRecoveryTests.cs: 55b68c7804f6ef6a156b571f70ccbdfaca00f0cd
  OfflineCPA/tests/TrueBalance.Tests/Vault/VaultLockTests.cs: 98e26331672cb2064c49628f3513800eae172c9e
  OfflineCPA/tests/TrueBalance.Tests/Vault/WrongTryTests.cs: 5cf67bd596727ce9eb37643cf983686101c88653
  OfflineCPA/tests/TrueBalance.Tests/SecureUploadStoreTests.cs: e7abee5785bce00869b0ed039773a11fcfb5aa48
  OfflineCPA/tests/TrueBalance.Tests/FolderWatchLogTests.cs: 233e7d97e6762cc53b49014f64494eb1031c6230
  OfflineCPA/src/Application/Ledger/GetLockedYears.cs: e96a48889b1fa6f1145a5b656531f28bce404d4e
  OfflineCPA/tests/TrueBalance.Tests/Vault/PurgeOriginalsRouteTests.cs: 61573dde4aba2016de8b938a74aa4202da895fe7
  OfflineCPA/src/Application/Reports/BuildReport.cs: 724ef6d8903d86c2cc7c89a6e4c56f1cd8b05be0
  OfflineCPA/src/Infrastructure/BooksKeys/BooksKeyStoreBase.cs: aa8eef8f8fe3190f8d2c1d39f54af22cd5b17178
  OfflineCPA/frontend/src/features/settings/SettingsScreen.tsx: 5247d0d9e33a0dedd2733b78c0097819c8321882
  OfflineCPA/tests/TrueBalance.Tests/Vault/VaultHygieneTests.cs: 56791b949626cf3cbecf33509c074ce2a13d306d
---
# Uploads

`IDocumentVault.SaveAsync` takes a stream, a length, the original file name, and a content type, and returns a `StoredUpload` (repo: OfflineCPA/src/Application/Interfaces/IDocumentVault.cs#L9-L28) (repo: OfflineCPA/src/Application/Uploads/StoredUpload.cs#L3-L9). `EncryptedFileVault` is the adapter, registered once so it can hold the key (repo: OfflineCPA/src/Infrastructure/Vault/VaultModule.cs#L9-L15).

`IStatementImporter` is the port for turning one file's content into statement rows, with CSV, OFX and PDF adapters (repo: OfflineCPA/src/Application/Interfaces/IStatementImporter.cs#L10-L15). It reads a stream, never a path. PDF output is experimental. See [[statement-import]].

## What the vault checks

Empty files and files over `MaxBytes` (default 20 MB) are rejected, by declared length and by bytes read. The extension must be in the allow list and the content type, when present, must be too (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L157-L207). The stored name is a new GUID in `N` format plus the extension, with `.enc` on disk. `SanitizeFileName` strips the directory part and null bytes; that cleaned name is data on `StoredUpload`, not the path (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L233-L244).

## Encryption and unlock

Files are sealed with AES-256-GCM: nonce, tag, ciphertext, with the file name authenticated (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L422-L431). A random 32-byte data key seals the files, and stays in memory while the vault is unlocked. `vault.json` (version 2) holds that key sealed with AES-256-GCM by a second key, PBKDF2-HMAC-SHA256 over the passphrase with its own salt (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L419-L420) (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L348-L362). The `Recovery` slot is null until a code is made. The first unlock creates `vault.json`; missing settings beside sealed files, damaged settings and a wrong passphrase all fail closed (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L267-L330). Unlock also seals leftover plain uploads and deletes each only after it opens again (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L389-L408).

## Changing the passphrase

A change opens the data key with the current passphrase and seals it again under the new one, which needs at least 12 characters. No stored document is touched (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L73-L92). On the first unlock of a version 1 vault, its passphrase key becomes the data key, so no document is encrypted again (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L284-L293). `vault.json` is written to a temporary file, flushed, then renamed over the old one (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L365-L375).

A passphrase change or recovery also records `LastPassphraseChangeAtUtc` in the book settings, so the Backups tab can say older backups still open with the old passphrase (repo: OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs#L104-L121). For backups, the vault exposes `CurrentDataKey()` while unlocked and the static `OpenKeySlots(settingsJson, secret, recovery)` to open a backup's own copy of `vault.json` (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L487-L520). See [[backups]].

A change does not replace the data key. Someone who has an older copy of `vault.json` and the passphrase it was made with can still recover that key. For a vault upgraded from version 1, the old passphrase and the old salt are enough. (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L284-L293) (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L348-L362)

## Recovery code

An unlocked vault, given its passphrase again, can make a recovery code: 128 random bits shown as eight groups of four. The `Recovery` slot then holds the data key sealed by a key derived from the code, with its own salt (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L94-L117). The request needs the JSON body `{"passphrase": "..."}`; a wrong one changes nothing. The code is returned once and is not stored. A new code replaces the slot, so the old code stops working. Recovery opens the data key with the code, sets a new passphrase and unlocks the vault; a wrong code gives the same message as a wrong passphrase (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L119-L152). A code works once: recovery clears the slot in the same settings write, and the response says to make a new one. A passphrase change keeps the code. Wrong passphrase tries and wrong recovery-code tries are counted separately, in memory. After 3 wrong answers in a row on one count, the next try waits, starting at 1 second and doubling up to 5 minutes, and that route returns 429 without checking the secret. A right answer resets only that count. Restarting the app resets both (repo: OfflineCPA/src/Application/Uploads/IWrongTryThrottle.cs#L1-L33) (repo: OfflineCPA/src/Infrastructure/Throttle/WrongTryThrottle.cs#L11-L103). Owner instructions are in `docs/privacy/vault-recovery.md`.

`GET /api/vault/status` reports whether a vault exists and whether it is open. `POST /api/vault/setup` sets the first passphrase and refuses a second one. `POST /api/vault/lock` drops the data key from memory. Unlock still creates the vault on first use (repo: OfflineCPA/src/Application/Interfaces/IVaultControl.cs#L6-L20) (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L462-L502). Routes: `GET /api/vault/status`, `POST /api/vault/setup`, `POST /api/vault/lock`, `POST /api/vault/unlock`, `POST /api/vault/change-passphrase`, `POST /api/vault/recovery-code`, `POST /api/vault/recover` and `POST /api/vault/purge-originals`, all on the vault endpoint module (repo: OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs#L21-L86). Purge needs a confirmation and an unlocked vault, returns an IRS retention warning, and deletes stored documents only (repo: OfflineCPA/src/Application/Uploads/PurgeOriginals.cs#L8-L19). See [[vendors]] for tax IDs sealed with the same key.

## Entry points

The paper inbox stores dropped files through the same vault path with the allow list extended to `.docx`, `.html`, `.htm` and `.txt`, then reads and masks them behind `IPaperReader`; see [[paper-inbox]] (repo: OfflineCPA/src/Infrastructure/Options/UploadOptions.cs#L11-L28).

`POST /api/upload` stores the file through the vault and, when an importer supports the extension, queues an import batch (repo: OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs#L18-L61). Form bodies stay in memory so no plain temporary file is written (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L189-L195).

`LocalFileProcessorService` scans `Bookkeeping:InputDirectory` every 30 seconds. While the vault is locked it leaves files where they are. Otherwise it moves a file to `processing`, saves a vault copy, queues a batch, and deletes the staging file. If queueing fails the file goes back (repo: OfflineCPA/src/Backend/Services/LocalFileProcessorService.cs#L59-L130).

## Tests

`VaultTests` covers the round trip, wrong passphrase, tampering, locked refusals, plain-text absence, folder intake, older uploads and purge (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/VaultTests.cs#L22-L66). `VaultPassphraseTests` covers the version 1 upgrade, the passphrase change, the interrupted write and passphrase-free logs (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/VaultPassphraseTests.cs#L81-L225). `VaultRecoveryTests` covers the recovery code (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/VaultRecoveryTests.cs#L38-L225). `VaultLockTests` covers status, setup, lock and the sealed value (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/VaultLockTests.cs#L28-L95). `WrongTryTests` covers the separate wait counts (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/WrongTryTests.cs#L54-L80). `SecureUploadStoreTests` keeps the hostile-name and allow-list cases against the vault (repo: OfflineCPA/tests/TrueBalance.Tests/SecureUploadStoreTests.cs#L1-L40). `FolderWatchLogTests` asserts the log has no original file name (repo: OfflineCPA/tests/TrueBalance.Tests/FolderWatchLogTests.cs#L28-L51).

## Change it safely

A new file type goes in a new adapter folder with its own module class; see [[network-gate]] for the convention. Do not build a path from the client file name, and do not write plain content to disk. Anything that persists or echoes extracted text passes [[pii-masking]] first.

## Purging originals takes one locked year (BG-010)

The purge used to delete every stored original at once, with no year and no check for anything still pointing at the file. It now names a year: `PurgeOriginals.HandleAsync(year, confirm)` asks `GetLockedYears` for the only years it may offer, defaults to the oldest locked one, and refuses a year that is not locked in a plain sentence (repo: OfflineCPA/src/Application/Uploads/PurgeOriginals.cs#L1-L60) (repo: OfflineCPA/src/Application/Ledger/GetLockedYears.cs#L1-L24). An original is refused, and listed with its reason, when a kept receipt still uses it or a line from it is still waiting in Sort and post; a posted entry does not refuse it, because the entry keeps its own values and refusing there would make the purge a no-op (repo: OfflineCPA/src/Application/Uploads/PurgeOriginals.cs#L60-L130). The vault deletes exactly the document ids it is given, under the allow-listed extensions only, so one year's purge cannot take another year's files (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L225-L250). `POST /api/vault/purge-originals` takes `{ year, confirm }` and answers with the year, the count, the locked years and the refusals; a year that is not locked answers 400 with the sentence (repo: OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs#L168-L168). `VaultTests.A_purge_takes_one_locked_year_and_leaves_the_other_alone`, `A_kept_receipt_keeps_the_original_it_is_kept_on` and `PurgeOriginalsRouteTests` hold it. The Settings dialog that offers this, and its mockup, are wave 2.

BG-242: the preview is built from vault file existence, not from the paper, batch and row records, which outlive the file. `PurgeOriginals` filters its originals through `IVaultControl.StoredDocumentIdsAsync`, and `EncryptedFileVault` answers it by listing the sealed file names — no key is needed, so the preview still answers while the vault is locked (repo: OfflineCPA/src/Application/Uploads/PurgeOriginals.cs#L137-L142) (repo: OfflineCPA/src/Application/Interfaces/IVaultControl.cs#L41-L46) (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L252-L270). A record whose file is gone is offered neither as purgeable nor as kept; the waiting-line and kept-receipt refusals still list every file that exists. `PurgeOriginalsRouteTests.After_a_successful_purge_the_preview_no_longer_offers_the_purged_file` holds it (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/PurgeOriginalsRouteTests.cs#L36-L62).

An upload with no dated line is filed under the year on the computer's own clock, not the UTC year, so a Dec 31 evening upload stays in that year (repo: OfflineCPA/src/Application/Uploads/PurgeOriginals.cs#L146-L147). The receipts index filters and prints import times the same way (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L989-L991). The test uses a fixed zone because CI runs in UTC (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/PurgeOriginalsRouteTests.cs#L83-L92).

## Plain copies and a new data key (TD-068)

`POST /api/vault/processed-originals` counts plain files under the upload folder's `processed` directory that already have a sealed copy, and deletes a plain file only after that sealed copy opens (repo: OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs#L119-L129). `POST /api/vault/rotate-key` takes a passphrase in the body, never in the query string. After the files re-seal, the books key is sealed again with the current vault key (repo: OfflineCPA/src/Infrastructure/BooksKeys/BooksKeyStoreBase.cs#L107-L107) (repo: OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs#L138-L156). The settings rewrite clears the recovery wrap, so the old recovery code cannot install the retired data key (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L790-L790). A backup made before the rotation stays on the old key. Settings calls both routes through the app client and clears the passphrase field after a success (repo: OfflineCPA/frontend/src/features/settings/SettingsScreen.tsx#L37-L46). `VaultHygieneTests` covers the sweep, a resume, a rollback, and a recovery code that no longer opens the vault (repo: OfflineCPA/tests/TrueBalance.Tests/Vault/VaultHygieneTests.cs#L41-L100). Round 13b on the exe read "Data key rotated. Every sealed file opens. The old key is retired." and then opened the card paper and the ledger.
