---
checked:
  docs/adr/0011-local-modular-monolith.md: 4792ef60fdc033c952b3dc6d252ba9138881bb26
  OfflineCPA/src/Domain/Ledger/IDomainEvent.cs: ba907ed5f4659c16c52c0e6250a48cf89af5390b
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 0a79256f1be875f9088a6d252a59522a010dc064
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 55d1f65aa1043ef8739653d958fa3cd0a875c299
  OfflineCPA/src/Domain/Entities/Period.cs: b1f38f82f6668a4eba80b9e8d8f9487d3eb3c4d5
  OfflineCPA/src/Application/Ledger/YearClose.cs: 3930c9f332f28100ecbd2777521524c139d67a03
  OfflineCPA/src/Application/Ledger/PostEntry.cs: 2465fa0f5ec5466bc679030183f4c0f2da821c9e
  OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs: e078a07f148ded05916849cad7fe8e3c0ae7108d
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 136e1292d7f0a128e12a624b2a6bf1ee9b27f165
  OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs: 4f1408224d3710b077716d95447a85ef3876c93f
  OfflineCPA/src/Domain/Entities/LedgerAuditRecord.cs: a364845a8971c0d605ea46a778e09261d8f282a4
  OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs: 232f2f6fae84496f2bbadfd75ca35309b5397b02
  OfflineCPA/src/Application/Ledger/LockPeriod.cs: 833e569f4f81c885c9e12ac0fba0a33822b74f06
  OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs: e9a88657b2bea914a76921239982eba4df689c19
  OfflineCPA/src/Application/Ledger/LedgerNetworkAttemptLog.cs: 97acf66ec4e0ad83f2dffc3397c4a2bf57d5d27a
  docs/architecture/modules.md: 3d9497c0c96c00fe368eac6fba2caba23dd4e726
  OfflineCPA/src/Application/Ledger/ExpenseTripAudit.cs: 76987a6331407568265fbc898ef28d9e1240a2a0
  OfflineCPA/src/Application/Ledger/LedgerReads.cs: e11abdb63181bd765cb03a741c507fccd3c8c598
  OfflineCPA/src/Application/Reports/BuildReport.cs: be5f16e0725a7fbde457fe3a936ed09cdd1b1768
---
# Event log

Domain events stay in memory on the aggregate. There is no broker. ADR 0011 (accepted) says dispatch is in-process, inside one transaction, plus an append-only table (repo: docs/adr/0011-local-modular-monolith.md#L16) (repo: OfflineCPA/src/Domain/Ledger/IDomainEvent.cs#L4).

## Events

`EntryDrafted`, `EntryPosted`, `EntryReversed`, `PeriodLocked`, and `PeriodReopened` are the five aggregate events. Their stored `EventType` strings come from the single event list: `LedgerAction` in `Domain/Enums` plus the `ToEventName()` mapping next to it; the old `LedgerEventType` class is deleted and existing audit rows keep reading the same strings (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L1-L50). Two more event types exist for the network gate; see [[network-gate]] and the last section. The aggregate adds the event only after the rule passes: draft at create, posted at post, reversed at reverse, and period locked at lock (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L73) (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L99) (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L137) (repo: OfflineCPA/src/Domain/Entities/Period.cs#L67). Year close raises that same `PeriodLocked` event once per month it locks (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L90-L97). Reopen raises `PeriodReopened` (repo: OfflineCPA/src/Domain/Entities/Period.cs#L78). A reversing entry is born Posted and does not raise `EntryPosted`. The original raises one `EntryReversed` (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L121-L137). A refused post is not an aggregate event, but it writes a row of its own: `PostRefused` (17) carries the entry id, the period id and the masked reason, saved before the original exception is rethrown, so the event log shows the attempt (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L22-L22) (repo: OfflineCPA/src/Application/Ledger/PostEntry.cs#L36-L53).

## Dispatcher and table

`DomainEventDispatcher` appends one `LedgerAuditRecords` row per event. It is injected, not created inside use cases: the use cases take `IDomainEventDispatcher`, registered once as `DomainEventDispatcher` in the host (repo: OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs#L1-L8) (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L125-L125). The summaries are fixed: `draft created`, `entry posted`, `entry reversed`, `period locked`, `period reopened` (repo: OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs#L12-L29). `PeriodLocked` stores a null journal-entry id and the period id (repo: OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs#L29). The row holds a local user id, a time, an action, an event type, one entity id, and that summary (repo: OfflineCPA/src/Domain/Entities/LedgerAuditRecord.cs#L6-L16).

The use case calls dispatch and then `SaveChanges`, so a thrown rule writes neither the entity nor the row (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L43-L45) (repo: OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs#L8-L10). The same order is in post, reverse, and lock (repo: OfflineCPA/src/Application/Ledger/PostEntry.cs#L55-L56) (repo: OfflineCPA/src/Application/Ledger/LockPeriod.cs#L27-L28).

`TR_LedgerAuditRecords_AppendOnly` raises on every update and delete (repo: OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs#L193-L205).

## Network gate rows

The gate writes two more actions to the same append-only table: `NetworkGateDenied` and `NetworkGateGranted`, with strings from `ToEventName()` (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L25-L50). The wired decorator `ScopedNetworkAttemptLog` opens a fresh scope per attempt, so the row is the only change that scope saves; see [[network-gate]]. They are not aggregate events; `LedgerNetworkAttemptLog` appends the row, and the summary carries only the sanitized adapter name and host (repo: OfflineCPA/src/Application/Ledger/LedgerNetworkAttemptLog.cs#L25-L47).

## Change it safely

Add the event on the aggregate, a `LedgerAction` value with its `ToEventName()` string, a dispatcher arm with a fixed summary, and a `LedgerTests` fact. Do not put a memo, a name, an account number, or a posting count in `Details` (repo: docs/architecture/modules.md#L31-L46). See [[ledger]], [[double-entry-invariants]], and [[network-gate]].

## Expense and trip actions (Release 2)

Actions 13 to 16 are `ExpenseCreated`, `ExpenseChanged`, `ExpensePosted` and `TripCreated`, added in that order so the existing numbers keep their meaning, and action 17 is `PostRefused` (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L18-L22). Each expense and trip row also carries the period the change belongs to, so the event log can name it (repo: OfflineCPA/src/Application/Ledger/ExpenseTripAudit.cs#L13-L50). The event-log report keeps the journal-entry and period ids on every row and resolves the entry's own date and the period name, so its columns are Date, Entry date, Period, Action, Details (repo: OfflineCPA/src/Application/Ledger/LedgerReads.cs#L22-L45) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L707-L728).
