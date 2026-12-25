---
checked:
  OfflineCPA/src/Domain/Entities/Posting.cs: a3ccfafecd9474d5b4f0d7e8f60e1271078a1521
  OfflineCPA/src/Domain/Ledger/Money.cs: b08e63d30eb0d492f57ca86d3da055ebd9653059
  OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs: 2eb7fb23ed48b273243ff54cc55f9a476cc4da50
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 83629e75cb778954866069bc386908cfd85c7604
  OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs: 57463a2304c40268de4c83d6d8e95954f1284b2c
  OfflineCPA/src/Domain/Entities/Period.cs: b1f38f82f6668a4eba80b9e8d8f9487d3eb3c4d5
  OfflineCPA/src/Application/Ledger/YearClose.cs: c0329869d0f1fd3ca0604b12995c67b9ec2a457a
  OfflineCPA/src/Application/Reconciliation/ReconcileAccount.cs: e34ede6a6b7091243140bf64c6ebce8b5636551d
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: d80ca6bd0110c536374697246c6b80b7d611d08c
  OfflineCPA/src/Domain/Ledger/LedgerRuleException.cs: 92027b237a61fba254c7ea8da00f866c1ecf3788
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs: afc1cdc58770ccf3c05ad0aa6ba2b61f35fbd665
  docs/ledger.md: 51282d21d02c112e038c86c4ca368e27d437e53e
---
# Double-entry invariants

A posting amount is a signed `decimal`. Positive is a debit and negative is a credit. There is no side column (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L5-L11). Zero amounts are rejected, and amounts with more than two decimal places are rejected without rounding, with one plain sentence that names no parameter (BG-157) (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L22-L31) (repo: OfflineCPA/src/Domain/Ledger/Money.cs#L8-L21). The column type is `numeric(18,2)` (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L100-L103).

## Draft, post, reverse

`CreateDraft` requires a non-empty memo of at most 500 characters, a date inside the period, an unlocked period, and at least one posting. A draft may be unbalanced (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L44-L75).

`Post` requires status Draft, at least two postings, a sum of exactly `0.00`, the entry's own period, and that period unlocked. It then sets status Posted (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L77-L100).

`Reverse` requires status Posted and no existing reversal. It does not edit the original lines. It returns a new Posted entry whose amounts are the negation, sets `ReversesEntryId` on the new entry and `ReversedByEntryId` on the original, and marks the original Reversed (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L102-L146). The reversal period must be unlocked and must contain the reversal date, so a locked period can be corrected from an open one (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L123-L126).

## Balances and locks

`IsInLedger` is true for Posted and Reversed. Both must be summed or the reversal would shift the account (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L36-L37) (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L26-L34).

`Period.Lock` throws when the period is already locked (repo: OfflineCPA/src/Domain/Entities/Period.cs#L59-L68). `Reopen` opens it again and does not change posted entries (repo: OfflineCPA/src/Domain/Entities/Period.cs#L70-L79). A locked period rejects new drafts and posts (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L58-L59) (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L94-L95). Closing a calendar year locks each month that is not already locked, and it refuses when debits and credits through 31 December differ (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L56-L99). Reopening a whole year goes through the same typed gate: `ReopenYear` reopens each locked period of the year through `ReopenPeriod` — one audit row per period — when the caller types exactly `UNLOCK` plus the year, and a wrong phrase leaves every period locked (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L144-L183).

A reconciled period protects its entries the same way a lock does, through the audit markers instead of a flag: `EnsureEntryEditableAsync` refuses changes to an entry dated in a period whose newest reconciliation marker (a `Reconciled` or `ReconciliationUndone` row) is a finish, so an undo lifts the block and a later finish raises it again (repo: OfflineCPA/src/Application/Reconciliation/ReconcileAccount.cs#L125-L150). BG-237 wired that check into `POST /api/ledger/entries/{id}/reverse`, the one route that changes a posted entry (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L39-L50). See [[ledger]].

Violations throw `LedgerRuleException`. The ledger routes map that failure to HTTP 400 (repo: OfflineCPA/src/Domain/Ledger/LedgerRuleException.cs#L4) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L17-L132). A wrong reopen phrase is HTTP 409 (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L71-L78), and so is a wrong whole-year phrase (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L80-L87).

## Change it safely

Change the check and the matching fact in `LedgerTests` together (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L15). The database triggers are a second line behind these rules; they do not check that postings balance (repo: docs/ledger.md#L95-L108). See [[ledger]] and [[event-log]].
