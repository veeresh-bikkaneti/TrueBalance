# ADR 0006: Encrypted single-file SQLite is the default store

- Status: Accepted (updated 2026-12-02: library, cipher and key handling decided)
- Date: 2026-11-21 (update: 2026-12-02)

## Context
The owner wants setup to be one bootstrap command for non-technical users. Today it needs Docker, Postgres, a terminal and an undocumented migration step.

## Decision
- Default store: one encrypted SQLite file (`truebalance.db` in the app's data folder). No Docker or Postgres needed. The file is opened with a random 32-byte books key the app manages (see Key handling), not with the user's passphrase directly.
- Postgres stays as an optional `ILedgerStore` adapter for larger users, and remains the store when `ConnectionStrings:DefaultConnection` is set (Docker and development).

### Library
The encryption library is SQLite3 Multiple Ciphers, brought in through the NuGet package `SQLite3MC.PCLRaw.bundle` 2.7.1 (MIT licence expression in the package's nuspec [Moderate 1/1: https://api.nuget.org/v3-flatcontainer/sqlite3mc.pclraw.bundle/2.7.1/sqlite3mc.pclraw.bundle.nuspec]; version 2.7.1 bundles SQLite3 Multiple Ciphers 2.7.1, based on SQLite 3.54.1 [Moderate 1/1, same nuspec]). It is used with `Microsoft.EntityFrameworkCore.Sqlite.Core`; the plain `Microsoft.EntityFrameworkCore.Sqlite` bundle is not used, because it brings an unencrypted SQLite build. The older free SQLCipher bundle, `SQLitePCLRaw.bundle_e_sqlcipher`, is deprecated on NuGet as "legacy" and is not used [Moderate 1/1: https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlcipher/].

### Cipher
The store helper picks the library's default cipher and configures nothing itself. That default is ChaCha20-Poly1305, the scheme SQLite3 Multiple Ciphers' own documentation names the default and its recommended one, and the docs name no stronger cipher for this use [Moderate 1/1: https://utelle.github.io/SQLite3MultipleCiphers/ — "ChaCha20 - Poly1305 HMAC (Default cipher scheme)"]. The helper lives in `OfflineCPA/src/Infrastructure/Data/Sqlite/` [Inferred — lands with the Windows app slice; re-checked at integration].

### Key handling
- A random 32-byte books key opens the file.
- Before a vault exists, the key is protected with Windows DPAPI for the current user (`ProtectedData` with `DataProtectionScope.CurrentUser`; Microsoft documents that only threads running under that user's context can unprotect it [High 2/2: https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata.protect and https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.dataprotectionscope]).
- When the vault is created, the key is re-wrapped with the vault's data key and the DPAPI copy is deleted. From then on locking TrueBalance locks the books, and the passphrase (or the one-use recovery code) opens them.
- The key never goes into a log, a URL, a config file, or a connection string that is logged.
- In Server mode on Linux, where DPAPI does not exist, the key is written to a key file with owner-only file permissions; the vault re-wrap still applies.

[Inferred — the port is `IBooksKeyStore` in `OfflineCPA/src/Application`, with a Windows adapter in `OfflineCPA/src/Infrastructure`; lands with the Windows app slice, and a test proves the wrong key cannot open the file and that creating the vault removes the DPAPI copy.]

### Masking key
The fingerprint key that tokenizes tax IDs and account numbers (`Pii:FingerprintKey`) is protected with Windows DPAPI for the current user in Desktop mode, so a copied data folder cannot be used to work tokens back into numbers. Server mode (Docker and development) keeps today's plain key file. [Inferred for the Desktop half; a test proves the Desktop key file on disk is not the raw key.]

## Consequences
- One-command bootstrap per OS becomes possible (`docs/specs/prompts/11-one-command-bootstrap.md`).
- Backups are a copy of one encrypted file plus the vault (`13-backups.md`).
- Losing the passphrase and the recovery code means losing the data; the wizard must say so clearly, and `docs/trust.md` says it in plain words.
- The plain words for all of this live in `docs/trust.md`; keep it current when this ADR changes.
