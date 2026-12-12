---
checked:
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 60a5b3d1e5b424ba8d60bd599e5a6072b3de7e87
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: 977f877a00faeb4836153d23d6d9716d5679bc4a
  OfflineCPA/src/Domain/Entities/Posting.cs: 53956565729f8b7d009c0bcc9997481f9ea6e4f5
  OfflineCPA/src/Domain/Entities/Period.cs: 16a4d8a22324b4810055652e4ca7d398e8c208e0
  OfflineCPA/src/Domain/Enums/JournalEntryStatus.cs: 8eb3b37ef9b17fad255980f39c475a6dfcde9fd3
  OfflineCPA/src/Application/Interfaces/ILedgerStore.cs: 7b0f6b911b6bc99576adddfe7d2de5d0cff2885c
  OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs: 90661e1bfccee7d4b583080eadcd2d6832249825
  OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs: 8caba5139d6a917a2b7e329906daccb6fc604132
  OfflineCPA/src/Application/Ledger/PostEntry.cs: 217aa96c2eb36a46c284a071ff1002b382aab670
  OfflineCPA/src/Application/Ledger/ReverseEntry.cs: 665601117957cf54098fa1a016081635d485de52
  OfflineCPA/src/Application/Ledger/LockPeriod.cs: 833e569f4f81c885c9e12ac0fba0a33822b74f06
  OfflineCPA/src/Application/Ledger/YearClose.cs: d175a8a56088910da08f50640ffd373409e35927
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: b564999653c3398d74a052b2ec47aeba638ea871
  OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs: e078a07f148ded05916849cad7fe8e3c0ae7108d
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs: 2acbc125af3c0bb70537d24866961e3bf0b47815
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs: 225e9f7f80cfc2f35b9735d79cc82121acbfae04
  docs/architecture/modules.md: 3d9497c0c96c00fe368eac6fba2caba23dd4e726
---
# Ledger

The ledger is the double-entry book: draft an entry, post it, reverse it, lock a period, close a calendar year, reopen one period, and read account balances (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L45-L131) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L104).

## Types and files

`JournalEntry` holds the header, postings, and status. `Posting` is one signed line. `Period` is the date window an entry belongs to (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L7-L22) (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L6-L13) (repo: OfflineCPA/src/Domain/Entities/Period.cs#L6-L14). Status is `Draft` (0), `Posted` (1), or `Reversed` (2) (repo: OfflineCPA/src/Domain/Enums/JournalEntryStatus.cs#L3-L8).

`ILedgerStore` is the port: find and add entries, find a period, read balances, append an audit row, and save (repo: OfflineCPA/src/Application/Interfaces/ILedgerStore.cs#L5-L14). `EfLedgerStore` is the Postgres adapter. Balances sum posting amounts on entries whose status is Posted or Reversed (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L8-L40).

## Entry points

Use cases are `CreateDraftEntry`, `PostEntry`, `ReverseEntry`, `LockPeriod`, `CloseYear`, `ReopenPeriod`, and `GetAccountBalances`. Create dispatches domain events and then calls `SaveChanges`. Post, reverse, and lock do the same (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L37-L39) (repo: OfflineCPA/src/Application/Ledger/PostEntry.cs#L29-L30) (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L36-L37) (repo: OfflineCPA/src/Application/Ledger/LockPeriod.cs#L27-L28). `CloseYear` locks each calendar month of one year that is not already locked, after posted debits and credits through 31 December match, and it counts unposted staged rows without posting them (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L44-L88). `ReopenPeriod` opens one locked period only when the caller types `UNLOCK` plus that period's name (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L111-L121).

`CreateDraftEntry` masks the entry memo and each line memo and `ReverseEntry` masks its memo, so no caller can store them raw; `PostStagedRow` skips a second pass because the importer already masked the description (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L30-L35) (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L30-L33).

Release 2 made three cleanups: `LedgerAction` is the one event list and `ToEventName()` next to it derives every stored or shown string (`LedgerEventType` is deleted; stored audit strings are unchanged, and `VendorPaymentLinked=6`/`VendorPaymentUnlinked=7` cover payment links, see [[vendors]]) (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L1-L30). The dispatcher is injected as `IDomainEventDispatcher` instead of `new` inside the four use cases (repo: OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs#L1-L8). `Period.LockedAtUtc` records when locking happened, set from `IClock` at lock time, never `DateTime.UtcNow`; periods locked before Release 2 keep null and read as "Lock time not recorded" (repo: OfflineCPA/src/Domain/Entities/Period.cs#L17-L51). Reopen clears that timestamp and does not change posted entries (repo: OfflineCPA/src/Domain/Entities/Period.cs#L55-L63). The audit table and its append-only trigger are untouched.

Routes stay thin. A ledger rule failure is HTTP 400. A wrong reopen phrase is HTTP 409 and the period stays locked. Until a later prompt there is no auth, so the user id is the constant `local` (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L104):

- `POST /api/ledger/entries`
- `POST /api/ledger/entries/{id}/post`
- `POST /api/ledger/entries/{id}/reverse`
- `POST /api/ledger/periods/{id}/lock`
- `POST /api/ledger/years/{year}/close`
- `POST /api/ledger/periods/{id}/reopen`
- `GET /api/ledger/balances`

## Invariants and tests

Balance and lock rules are on [[double-entry-invariants]]. The audit row for each event is on [[event-log]].

Behavior tests live in `LedgerTests` (reject unbalanced posts, reversals, locked periods, audit rows) (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L11-L15). Namespace rules live in `LedgerArchitectureTests` (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs#L22-L108).

## Change it safely

Put a new rule on the entity method, then on the use case that calls it, then on `EfLedgerStore` if the query changes, and add a fact in `LedgerTests`. A new type that touches `JournalEntry`, `Posting`, `Period`, `LedgerAuditRecord`, or `IDomainEvent` must stay in a namespace from the module table (repo: docs/architecture/modules.md#L7-L19). Posted entries are not edited in place. `JournalEntry` has no public property setters (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L65-L73).
