---
checked:
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: b22e076ae304800c3a021057a29752f9db8872b7
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: c1ad9ae58c97cd42b1dfb14f14a4246b9c676fb1
  OfflineCPA/src/Domain/Entities/Posting.cs: 53956565729f8b7d009c0bcc9997481f9ea6e4f5
  OfflineCPA/src/Domain/Entities/Period.cs: 8fc4aa4ef88e8a3704f79f9eff1d8523f9745f9e
  OfflineCPA/src/Domain/Enums/JournalEntryStatus.cs: 8eb3b37ef9b17fad255980f39c475a6dfcde9fd3
  OfflineCPA/src/Application/Interfaces/ILedgerStore.cs: a970acde733eb14ed023faa8df6dac74894828c6
  OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs: 0073d4257ab472b4d26919607ffd547cca917bad
  OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs: ee70bae97edc36995c7c65f926921d23091064b8
  OfflineCPA/src/Application/Ledger/PostEntry.cs: 217aa96c2eb36a46c284a071ff1002b382aab670
  OfflineCPA/src/Application/Ledger/ReverseEntry.cs: 3df8c6d01fa9ddf191065fdc7583228ad1e039ac
  OfflineCPA/src/Application/Ledger/LockPeriod.cs: 833e569f4f81c885c9e12ac0fba0a33822b74f06
  OfflineCPA/src/Application/Reports/BuildReport.cs: 71bc49daf04e3e343f400923d2b5c95b4dc02566
  OfflineCPA/src/Backend/LedgerRequests.cs: cd02a916185db8645f80fa8eb129a211e71c22e7
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 665bd731432a20ced6b326b434a8c548e65b7d43
  OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs: e078a07f148ded05916849cad7fe8e3c0ae7108d
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs: 2acbc125af3c0bb70537d24866961e3bf0b47815
  OfflineCPA/tests/TrueBalance.Tests/Ledger/JournalReferenceTests.cs: 409e1292e2a651658f4fb7d8cb1ad86362262d2d
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs: 225e9f7f80cfc2f35b9735d79cc82121acbfae04
  docs/architecture/modules.md: 3d9497c0c96c00fe368eac6fba2caba23dd4e726
---
# Ledger

The ledger is the double-entry book: draft an entry, post it, reverse it, lock a period, and read account balances (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L50-L138) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L72).

## Types and files

`JournalEntry` holds the header, an optional source-document reference, postings, and status. `Posting` is one signed line. `Period` is the date window an entry belongs to (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L12-L23) (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L6-L13) (repo: OfflineCPA/src/Domain/Entities/Period.cs#L6-L14). Status is `Draft` (0), `Posted` (1), or `Reversed` (2) (repo: OfflineCPA/src/Domain/Enums/JournalEntryStatus.cs#L3-L8).

`ILedgerStore` is the port: find and add entries, find a period, read balances, append an audit row, and save (repo: OfflineCPA/src/Application/Interfaces/ILedgerStore.cs#L5-L14). `EfLedgerStore` is the Postgres adapter. Balances sum posting amounts on entries whose status is Posted or Reversed (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L8-L40).

## Entry points

Use cases are `CreateDraftEntry`, `PostEntry`, `ReverseEntry`, `LockPeriod`, and `GetAccountBalances`. Create dispatches domain events and then calls `SaveChanges`. Post, reverse, and lock do the same (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L43-L45) (repo: OfflineCPA/src/Application/Ledger/PostEntry.cs#L29-L30) (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L40-L42) (repo: OfflineCPA/src/Application/Ledger/LockPeriod.cs#L27-L28).

`CreateDraftEntry` masks the entry memo, each line memo, and the reference, and `ReverseEntry` masks its reason, so no caller can store them raw; `PostStagedRow` skips a second pass because the importer already masked the description (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L33-L41) (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L35-L36).

A reference is optional and at most 100 characters. Blank stores nothing. A reversal copies the original reference and links both ways (`ReversesEntryId` and `ReversedByEntryId`). The general ledger Entry column shows the reference when it is set, and the entry id when it is not (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L121-L130) (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L57-L63) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L170-L173). `POST /api/ledger/entries` accepts the same optional reference (repo: OfflineCPA/src/Backend/LedgerRequests.cs#L5-L5) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L20-L20).

Release 2 made three cleanups: `LedgerAction` is the one event list and `ToEventName()` next to it derives every stored or shown string (`LedgerEventType` is deleted; stored audit strings are unchanged, and `VendorPaymentLinked=6`/`VendorPaymentUnlinked=7` cover payment links, see [[vendors]]) (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L1-L30). The dispatcher is injected as `IDomainEventDispatcher` instead of `new` inside the four use cases (repo: OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs#L1-L8). `Period.LockedAtUtc` records when locking happened, set from `IClock` at lock time, never `DateTime.UtcNow`; periods locked before Release 2 keep null and read as "Lock time not recorded" (repo: OfflineCPA/src/Domain/Entities/Period.cs#L17-L51). The audit table and its append-only trigger are untouched.

Routes, all thin, map a rule failure to HTTP 400. Until a later prompt there is no auth, so the user id is the constant `local` (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L72):

- `POST /api/ledger/entries`
- `POST /api/ledger/entries/{id}/post`
- `POST /api/ledger/entries/{id}/reverse`
- `POST /api/ledger/periods/{id}/lock`
- `GET /api/ledger/balances`

## Invariants and tests

Balance and lock rules are on [[double-entry-invariants]]. The audit row for each event is on [[event-log]].

Behavior tests live in `LedgerTests` (reject unbalanced posts, reversals, locked periods, audit rows) (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L11-L15). `JournalReferenceTests` repeats the unbalanced post, the linked reversal plus its audit row, and the locked-period refusal on the encrypted SQLite store, and checks that the general ledger prefers the reference (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/JournalReferenceTests.cs#L22-L159). A reversal with a blank reason is refused before any row is written (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L26-L27). Post still refuses an unbalanced decimal total and an entry with fewer than two lines (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L87-L91). Namespace rules live in `LedgerArchitectureTests` (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs#L22-L108).

## Change it safely

Put a new rule on the entity method, then on the use case that calls it, then on `EfLedgerStore` if the query changes, and add a fact in `LedgerTests`. A new type that touches `JournalEntry`, `Posting`, `Period`, `LedgerAuditRecord`, or `IDomainEvent` must stay in a namespace from the module table (repo: docs/architecture/modules.md#L7-L19). Posted entries are not edited in place. `JournalEntry` has no public property setters (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L65-L73).
