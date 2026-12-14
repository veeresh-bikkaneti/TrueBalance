---
checked:
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: 629b0c43d4398f4b9395c4d4521a98351bb86f45
  OfflineCPA/src/Domain/Entities/Posting.cs: 53956565729f8b7d009c0bcc9997481f9ea6e4f5
  OfflineCPA/src/Domain/Ledger/Money.cs: a2a10d99251e73d37eedc059e1b804a57e1e3f36
  OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs: e0eb1073a6d67100c113d5056866af929a0e1198
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 55d1f65aa1043ef8739653d958fa3cd0a875c299
  OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs: 319b6f581f46d8654895a1e7bb2aaddc1bef31de
  OfflineCPA/src/Domain/Entities/Period.cs: 8261452477d2f57857daaed57844c9ebcfa4bd21
  OfflineCPA/src/Domain/Ledger/LedgerRuleException.cs: 92027b237a61fba254c7ea8da00f866c1ecf3788
  OfflineCPA/src/Backend/Program.cs: 4d72d8c1e5798e7106b93ac9c6181a391c03953e
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs: 2acbc125af3c0bb70537d24866961e3bf0b47815
  docs/ledger.md: 2eba6c35c8c780c81a1572e5362ff66584445921
---
# Double-entry invariants

A posting amount is a signed `decimal`. Positive is a debit and negative is a credit. There is no side column (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L5-L11). Zero amounts are rejected, and amounts with more than two decimal places are rejected without rounding (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L22-L31) (repo: OfflineCPA/src/Domain/Ledger/Money.cs#L3-L19). The column type is `numeric(18,2)` (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L93-L96).

## Draft, post, reverse

`CreateDraft` requires a non-empty memo of at most 500 characters, a date inside the period, an unlocked period, and at least one posting. A draft may be unbalanced (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L44-L75).

`Post` requires status Draft, at least two postings, a sum of exactly `0.00`, the entry's own period, and that period unlocked. It then sets status Posted (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L77-L100).

`Reverse` requires status Posted and no existing reversal. It does not edit the original lines. It returns a new Posted entry whose amounts are the negation, sets `ReversesEntryId` on the new entry and `ReversedByEntryId` on the original, and marks the original Reversed (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L102-L139). The reversal period must be unlocked and must contain the reversal date, so a locked period can be corrected from an open one (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L116-L119).

## Balances and locks

`IsInLedger` is true for Posted and Reversed. Both must be summed or the reversal would shift the account (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L36-L37) (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L26-L34).

`Period.Lock` can run once. There is no unlock method (repo: OfflineCPA/src/Domain/Entities/Period.cs#L41-L49). A locked period rejects new drafts and posts (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L58-L59) (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L94-L95).

Violations throw `LedgerRuleException`. The ledger routes map that failure to HTTP 400 (repo: OfflineCPA/src/Domain/Ledger/LedgerRuleException.cs#L4) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L72).

## Change it safely

Change the check and the matching fact in `LedgerTests` together (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L15). The database triggers are a second line behind these rules; they do not check that postings balance (repo: docs/ledger.md#L95-L108). See [[ledger]] and [[event-log]].
