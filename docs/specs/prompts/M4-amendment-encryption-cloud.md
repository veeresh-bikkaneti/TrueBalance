# M4 amendment: encrypt the books (paste into the running M4 session)

This replaces parts of the M4 prompt you were given. Everything not named here stays as it was. Veeresh decided this; it is not optional.

## Replaces the "Store" decision and the ADR 0006 "MVP note"

- **Store.** The app's default store becomes one SQLite file, **encrypted as a whole** with SQLite3 Multiple Ciphers through the NuGet package `SQLite3MC.PCLRaw.bundle` 2.7.1 (MIT licence, published 2026-11-15 by the cipher's own author, not deprecated [Moderate 1/1, nuget.org registration data, checked 2026-12-02]), used with `Microsoft.EntityFrameworkCore.Sqlite.Core` (not the plain `...Sqlite` package, which brings an unencrypted SQLite). Use the library's default cipher unless its own docs say another is stronger for this use; tag what you choose. The older free SQLCipher bundle (`SQLitePCLRaw.bundle_e_sqlcipher`) is marked "Legacy" on NuGet: don't use it. Postgres stays as an option for Docker, chosen only when `ConnectionStrings:DefaultConnection` is set.
- **Books key.** A random 32-byte books key opens the file. Before a vault exists (step 1 runs before step 2), the key is protected with Windows DPAPI for the current user. When the vault is created in step 2, the key is re-wrapped with the vault's data key and the DPAPI copy is deleted, so from then on locking TrueBalance closes and locks the books, and unlocking opens them. The key never goes into a log, a URL, a config file or a connection string that is logged.
- **Masking key.** The fingerprint key that tokenizes tax IDs and account numbers stops being a plain file in Desktop mode: it is protected with Windows DPAPI for the current user, so a copied data folder can't be used to work tokens back into numbers. Server mode (Docker and development) keeps today's file. A test proves the Desktop key file on disk is not the raw key.
- **Why.** A copied data folder, a lost laptop or a stray backup must not expose amounts, payees or the means to reverse masked numbers. Veeresh asked for it to be built right the first time.

ADR 0006 gets an update naming the library, the cipher and the key handling (not an "MVP note" saying the file is unencrypted). `docs/trust.md` says the books file is encrypted and opens only with their passphrase once it is set.

## Replaces Part B (now items 5 to 10; Part C becomes items 11 to 15, Part D 17, Part E 18 to 19)

### Part B: the encrypted SQLite store (S6.1.1)

5. **Pick the store.** `ConnectionStrings:DefaultConnection` set means Postgres, as today. Otherwise the encrypted SQLite file at `<data folder>\truebalance.db` (Server mode with no connection string uses `data/truebalance.db` under the content root). Register it in one place, so nothing else knows which store it got.
6. **Books key port.** Add `IBooksKeyStore` in Application (get the key, re-wrap on vault creation, forget on lock) with a Windows adapter (DPAPI, then vault-wrapped) and a test adapter. Verify the DPAPI API and its scope on a primary source and tag it. In Server mode on Linux, where DPAPI doesn't exist, the key file is protected with owner-only file permissions and the vault re-wrap still applies; say so in the wiki.
7. **Open, lock, unlock.** The connection is opened with the key only when it is available. While the books are locked, every route that needs the database returns the existing "Unlock the books first." error, and `GET /api/vault/status` keeps working. Locking disposes every open connection and clears the connection pool. Migrations run when the books first open, not at process start. In Desktop mode, when a vault exists and is locked, the window opens on step 2's route (if that needs a change under `frontend/src`, stop and report it instead).
8. **SQLite context and migrations.** Add `SqliteOfflineCPADbContext : OfflineCPADbContext` with its own migrations folder (`Infrastructure/Data/Sqlite/Migrations`) and one initial migration generated with `dotnet ef`. Set `temp_store` to memory; verify on the library's docs that its journal and WAL files are encrypted too, and tag it.
9. **Money stays exact.** The model sets `numeric(18,2)` and `numeric(10,1)` column types. In SQLite a NUMERIC column can turn a decimal into a floating-point REAL; verify that on SQLite's own "Datatypes" page and tag it. In the SQLite context, store these as TEXT, as EF Core does by default for `decimal`. Any query that sums, orders or compares a `decimal` in SQL must still work on SQLite (EF Core's SQLite provider has limits here; verify on its docs and tag): move such math into memory in the store adapter where needed, never into the Domain.
10. **Prove it.** Run the whole existing backend suite against encrypted SQLite as well as the in-memory provider where tests use a real database, and add: money round-trip (`0.10 + 0.20 == 0.30`, `12345678901234.56`); a posted entry's balances on SQLite; opening the file with the wrong key or with a plain SQLite connection fails; after a full statement import of fake data, the `.db` bytes hold no fake SSN, account number, phone, email, street, memo text or amount string; locking makes a database route return "Unlock the books first." and unlocking brings it back; creating the vault removes the DPAPI-wrapped key.

## Adds to Helper 1's job

Books key port and its adapters, encrypted SQLite context, the open, lock and unlock behaviour, and their tests. You now also own `Application` files for `IBooksKeyStore`, the Windows and test adapters in `Infrastructure`, and the vault code that re-wraps the books key at creation (change only what the re-wrap needs).

## Adds to the gates

- The wrong key or a plain SQLite connection can't open the file; after an import of fake data, the `.db` bytes hold no fake PII, memo text or amount string.
- Lock closes the books and unlock reopens them; creating the vault removes the DPAPI-wrapped books key; the Desktop masking key on disk is not the raw key.

## New caps

Token cap 210k counted, turn cap 70, estimate 160k and 55 turns. Every reply now starts `Turn n of 70`. Restate your sharpen lines 3, 5, 6 and 7 with these changes in your next reply, then carry on.
