---
checked:
  docs/adr/0011-local-modular-monolith.md: 4792ef60fdc033c952b3dc6d252ba9138881bb26
  OfflineCPA/src/Domain/Ledger/IDomainEvent.cs: ba907ed5f4659c16c52c0e6250a48cf89af5390b
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 665bd731432a20ced6b326b434a8c548e65b7d43
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 60a5b3d1e5b424ba8d60bd599e5a6072b3de7e87
  OfflineCPA/src/Domain/Entities/Period.cs: 3d0964695d0b9a2809ce5430c08e6ea48895d4c7
  OfflineCPA/src/Application/Ledger/YearClose.cs: 798b3bc4420e8474f0b72e4247873fba47c033dd
  OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs: e078a07f148ded05916849cad7fe8e3c0ae7108d
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 647b278544122565482c1bc79c8e060a5fad23f2
  OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs: 6640b6e7da0cc94da495a04acc1ca2af7e26a78b
  OfflineCPA/src/Domain/Entities/LedgerAuditRecord.cs: a364845a8971c0d605ea46a778e09261d8f282a4
  OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs: 8caba5139d6a917a2b7e329906daccb6fc604132
  OfflineCPA/src/Application/Ledger/PostEntry.cs: 217aa96c2eb36a46c284a071ff1002b382aab670
  OfflineCPA/src/Application/Ledger/LockPeriod.cs: 833e569f4f81c885c9e12ac0fba0a33822b74f06
  OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs: e9a88657b2bea914a76921239982eba4df689c19
  OfflineCPA/src/Application/Ledger/LedgerNetworkAttemptLog.cs: 97acf66ec4e0ad83f2dffc3397c4a2bf57d5d27a
  docs/architecture/modules.md: 3d9497c0c96c00fe368eac6fba2caba23dd4e726
---
# Event log

Domain events stay in memory on the aggregate. There is no broker. ADR 0011 (accepted) says dispatch is in-process, inside one transaction, plus an append-only table (repo: docs/adr/0011-local-modular-monolith.md#L16) (repo: OfflineCPA/src/Domain/Ledger/IDomainEvent.cs#L4).

## Events

`EntryDrafted`, `EntryPosted`, `EntryReversed`, and `PeriodLocked` are the four aggregate events. Their stored `EventType` strings come from the single event list: `LedgerAction` in `Domain/Enums` plus the `ToEventName()` mapping next to it; the old `LedgerEventType` class is deleted and existing audit rows keep reading the same strings (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L1-L30). Two more event types exist for the network gate; see [[network-gate]] and the last section. The aggregate adds the event only after the rule passes: draft at create, posted at post, reversed at reverse, and period locked at lock (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L67) (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L93) (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L130) (repo: OfflineCPA/src/Domain/Entities/Period.cs#L52). Year close raises that same `PeriodLocked` event once per month it locks (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L78-L84). Reopen does not raise an event (repo: OfflineCPA/src/Domain/Entities/Period.cs#L57-L63). A reversing entry is born Posted and does not raise `EntryPosted`. The original raises one `EntryReversed` (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L115-L130).

## Dispatcher and table

`DomainEventDispatcher` appends one `LedgerAuditRecords` row per event. It is injected, not created inside use cases: the use cases take `IDomainEventDispatcher`, registered once as `DomainEventDispatcher` in the host (repo: OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs#L1-L8) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L102-L106). The summaries are fixed: `draft created`, `entry posted`, `entry reversed`, `period locked` (repo: OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs#L12-L29). `PeriodLocked` stores a null journal-entry id and the period id (repo: OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs#L29). The row holds a local user id, a time, an action, an event type, one entity id, and that summary (repo: OfflineCPA/src/Domain/Entities/LedgerAuditRecord.cs#L6-L16).

The use case calls dispatch and then `SaveChanges`, so a thrown rule writes neither the entity nor the row (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L37-L39) (repo: OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs#L8-L10). The same order is in post, reverse, and lock (repo: OfflineCPA/src/Application/Ledger/PostEntry.cs#L29-L30) (repo: OfflineCPA/src/Application/Ledger/LockPeriod.cs#L27-L28).

`TR_LedgerAuditRecords_AppendOnly` raises on every update and delete (repo: OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs#L193-L205).

## Network gate rows

The gate writes two more actions to the same append-only table: `NetworkGateDenied` and `NetworkGateGranted`, with strings from `ToEventName()` (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L3-L30). The wired decorator `ScopedNetworkAttemptLog` opens a fresh scope per attempt, so the row is the only change that scope saves; see [[network-gate]]. They are not aggregate events; `LedgerNetworkAttemptLog` appends the row, and the summary carries only the sanitized adapter name and host (repo: OfflineCPA/src/Application/Ledger/LedgerNetworkAttemptLog.cs#L25-L47).

## Change it safely

Add the event on the aggregate, a `LedgerAction` value with its `ToEventName()` string, a dispatcher arm with a fixed summary, and a `LedgerTests` fact. Do not put a memo, a name, an account number, or a posting count in `Details` (repo: docs/architecture/modules.md#L31-L46). See [[ledger]], [[double-entry-invariants]], and [[network-gate]].
