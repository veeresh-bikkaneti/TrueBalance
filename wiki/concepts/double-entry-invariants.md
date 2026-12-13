---
checked:
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: 33e349fb1cbd96f500de55a0fb392b4f8ad32a71
  OfflineCPA/src/Domain/Entities/Posting.cs: 53956565729f8b7d009c0bcc9997481f9ea6e4f5
  OfflineCPA/src/Domain/Ledger/Money.cs: a2a10d99251e73d37eedc059e1b804a57e1e3f36
  OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs: 1e685b5a9118cb505c5ecc1fcbe097f3a39389c5
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 60a5b3d1e5b424ba8d60bd599e5a6072b3de7e87
  OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs: edbe638c0bc6db81a11d9cd9f456ba051a412648
  OfflineCPA/src/Domain/Entities/Period.cs: 16a4d8a22324b4810055652e4ca7d398e8c208e0
  OfflineCPA/src/Application/Ledger/YearClose.cs: a83434ce3100357ed38a7b1fc2dcbc8fa1b2c585
  OfflineCPA/src/Domain/Ledger/LedgerRuleException.cs: 92027b237a61fba254c7ea8da00f866c1ecf3788
  OfflineCPA/src/Backend/Program.cs: 4d72d8c1e5798e7106b93ac9c6181a391c03953e
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs: 2acbc125af3c0bb70537d24866961e3bf0b47815
  docs/ledger.md: 51282d21d02c112e038c86c4ca368e27d437e53e
---
# Double-entry invariants

A posting amount is a signed `decimal`. Positive is a debit and negative is a credit. There is no side column (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L5-L11). Zero amounts are rejected, and amounts with more than two decimal places are rejected without rounding (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L22-L31) (repo: OfflineCPA/src/Domain/Ledger/Money.cs#L3-L19). The column type is `numeric(18,2)` (repo: OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs#L93-L96).

## Draft, post, reverse

`CreateDraft` requires a non-empty memo of at most 500 characters, a date inside the period, an unlocked period, and at least one posting. A draft may be unbalanced (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L40-L68).

`Post` requires status Draft, at least two postings, a sum of exactly `0.00`, the entry's own period, and that period unlocked. It then sets status Posted (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L71-L93).

`Reverse` requires status Posted and no existing reversal. It does not edit the original lines. It returns a new Posted entry whose amounts are the negation, sets `ReversesEntryId` on the new entry and `ReversedByEntryId` on the original, and marks the original Reversed (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L96-L131). The reversal period must be unlocked and must contain the reversal date, so a locked period can be corrected from an open one (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L110-L113).

## Balances and locks

`IsInLedger` is true for Posted and Reversed. Both must be summed or the reversal would shift the account (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L32-L36) (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L26-L34).

`Period.Lock` throws when the period is already locked (repo: OfflineCPA/src/Domain/Entities/Period.cs#L44-L53). `Reopen` opens it again and does not change posted entries (repo: OfflineCPA/src/Domain/Entities/Period.cs#L55-L63). A locked period rejects new drafts and posts (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L53-L54) (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L88-L89). Closing a calendar year locks each month that is not already locked, and it refuses when debits and credits through 31 December differ (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L44-L88).

Violations throw `LedgerRuleException`. The ledger routes map that failure to HTTP 400 (repo: OfflineCPA/src/Domain/Ledger/LedgerRuleException.cs#L4) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L15-L74). A wrong reopen phrase is HTTP 409 (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L76-L85).

## Change it safely

Change the check and the matching fact in `LedgerTests` together (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L15). The database triggers are a second line behind these rules; they do not check that postings balance (repo: docs/ledger.md#L95-L108). See [[ledger]] and [[event-log]].
