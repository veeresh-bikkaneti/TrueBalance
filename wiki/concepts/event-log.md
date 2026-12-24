---
checked:
  docs/adr/0011-local-modular-monolith.md: 4792ef60fdc033c952b3dc6d252ba9138881bb26
  OfflineCPA/src/Domain/Ledger/IDomainEvent.cs: ba907ed5f4659c16c52c0e6250a48cf89af5390b
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 9f3d23a7dea6c71c79fdcd551652671196a92b33
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 55d1f65aa1043ef8739653d958fa3cd0a875c299
  OfflineCPA/src/Domain/Entities/Period.cs: b1f38f82f6668a4eba80b9e8d8f9487d3eb3c4d5
  OfflineCPA/src/Application/Ledger/YearClose.cs: aaf0ee9b2db3387c173695acda586e96a9d8fd83
  OfflineCPA/src/Application/Ledger/PostEntry.cs: fe7d10caab0365c906656f218304235e94c10ec5
  OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs: e078a07f148ded05916849cad7fe8e3c0ae7108d
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 89668340e2ca3d05bc3fdae62ee3e79f84f15588
  OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs: 4f1408224d3710b077716d95447a85ef3876c93f
  OfflineCPA/src/Domain/Entities/LedgerAuditRecord.cs: a364845a8971c0d605ea46a778e09261d8f282a4
  OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs: 11ea4fe9e99ef9979a7ba929782c120691da370a
  OfflineCPA/src/Application/Ledger/LockPeriod.cs: 833e569f4f81c885c9e12ac0fba0a33822b74f06
  OfflineCPA/src/Infrastructure/Migrations/20261125000000_LedgerCore.cs: e9a88657b2bea914a76921239982eba4df689c19
  OfflineCPA/src/Application/Ledger/LedgerNetworkAttemptLog.cs: 97acf66ec4e0ad83f2dffc3397c4a2bf57d5d27a
  docs/architecture/modules.md: 3d9497c0c96c00fe368eac6fba2caba23dd4e726
  OfflineCPA/src/Application/Ledger/ExpenseTripAudit.cs: 4676c31199a4d029534996f5f3f668331c2d25a4
  OfflineCPA/src/Application/Ledger/LedgerReads.cs: 7aed4ffe57f157b7d7288dc88bff5684c4c032fe
  OfflineCPA/src/Application/Reports/BuildReport.cs: c2e95252b60b5772d26545c62eec031a06b67cc7
  OfflineCPA/src/Application/Reconciliation/ReconciliationMarkerText.cs: 1fbe776780e8fcd91f36e70d67a6bd48d416c6fe
  OfflineCPA/src/Application/Reconciliation/ReconciliationSummary.cs: 6d9bc2557c6c84362e41b92345d5914570e2337c
  OfflineCPA/src/Application/Reconciliation/ReconcileAccount.cs: e34ede6a6b7091243140bf64c6ebce8b5636551d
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

## Reconciliation markers (BG-238)

Finishing a reconciliation writes a `Reconciled` row and undoing writes a `ReconciliationUndone` row, both against the statement period; since BG-238 their details name the account as an internal id, so the state can be read back per account: `reconciliation through 2026-01-31: 13 cleared lines, ending balance 4070.00, difference 0.00; account <guid>` for a finish and `reconciliation through 2026-01-31 undone; account <guid>` for an undo (repo: OfflineCPA/src/Application/Reconciliation/ReconciliationMarkerText.cs#L35-L46) (repo: OfflineCPA/src/Application/Reconciliation/ReconcileAccount.cs#L100-L101) (repo: OfflineCPA/src/Application/Reconciliation/ReconcileAccount.cs#L162-L162). The id is an internal identifier, never a name or an account number; markers written before BG-238 carry no account and stay unattributable, which reads as not reconciled — the safe direction (repo: OfflineCPA/src/Application/Reconciliation/ReconciliationMarkerText.cs#L49-L66). `ReconciliationSummary.ReconciledAccountsAsync` reads the rows newest first and the first marker per account wins, so an undo lifts the state and a later finish raises it again (repo: OfflineCPA/src/Application/Reconciliation/ReconciliationSummary.cs#L28-L52). The CPA packet's reconciliation report and the reports screen's reconciliation note both read this summary; see [[ledger]].

## Change it safely

Add the event on the aggregate, a `LedgerAction` value with its `ToEventName()` string, a dispatcher arm with a fixed summary, and a `LedgerTests` fact. Do not put a memo, a name, an account number, or a posting count in `Details` (repo: docs/architecture/modules.md#L31-L46). See [[ledger]], [[double-entry-invariants]], and [[network-gate]].

## Expense and trip actions (Release 2)

Actions 13 to 16 are `ExpenseCreated`, `ExpenseChanged`, `ExpensePosted` and `TripCreated`, added in that order so the existing numbers keep their meaning, and action 17 is `PostRefused` (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L18-L22). Actions 23 and 24 are `ProcessedOriginalsSwept` and `DataKeyRotated`, appended after `ReconciliationUndone` so the earlier numbers stay put (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L28-L29) (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L60-L61). The vault routes write those two rows through the ledger store. A failure to write the row is logged and does not fail the sweep or the rotation. Each expense and trip row also carries the period the change belongs to, so the event log can name it (repo: OfflineCPA/src/Application/Ledger/ExpenseTripAudit.cs#L13-L50). The event-log report keeps the journal-entry and period ids on every row and resolves the entry's own date and the period name, so its columns are Date, Entry date, Period, Action, Details (repo: OfflineCPA/src/Application/Ledger/LedgerReads.cs#L22-L45) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L707-L728).
