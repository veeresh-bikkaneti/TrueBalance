---
checked:
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: 55d1f65aa1043ef8739653d958fa3cd0a875c299
  OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs: 64601a9b74058f0cd8fbc77d463b429ceae39daf
  OfflineCPA/src/Domain/Entities/Posting.cs: 53956565729f8b7d009c0bcc9997481f9ea6e4f5
  OfflineCPA/src/Domain/Entities/Period.cs: b1f38f82f6668a4eba80b9e8d8f9487d3eb3c4d5
  OfflineCPA/src/Domain/Enums/JournalEntryStatus.cs: 8eb3b37ef9b17fad255980f39c475a6dfcde9fd3
  OfflineCPA/src/Application/Interfaces/ILedgerStore.cs: 2a284eb3abe502cc132a9d59b76eaf98745ec26c
  OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs: b8ff98354722844dcacd50fc2c3dfd65d010e9b0
  OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs: 232f2f6fae84496f2bbadfd75ca35309b5397b02
  OfflineCPA/src/Application/Ledger/PostEntry.cs: 217aa96c2eb36a46c284a071ff1002b382aab670
  OfflineCPA/src/Application/Ledger/ReverseEntry.cs: 1953d828955b13dae0a285de27168cbbfae89ad4
  OfflineCPA/src/Application/Ledger/LockPeriod.cs: 833e569f4f81c885c9e12ac0fba0a33822b74f06
  OfflineCPA/src/Application/Ledger/YearClose.cs: ab355812be7cd0a7c7477124b952f948573171fe
  OfflineCPA/src/Application/Reports/BuildReport.cs: aab0c939e788d61222a0b7d2bd10ba79b44850f2
  OfflineCPA/src/Backend/LedgerRequests.cs: 89e3545bc804085340417d2fc274670e7031da6e
  OfflineCPA/src/Domain/Enums/LedgerAction.cs: 3f5dad34c94b192dbe392a206cc00c155e7ff8cf
  OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs: e078a07f148ded05916849cad7fe8e3c0ae7108d
  OfflineCPA/src/Backend/Endpoints/AccountEndpoints.cs: e360b9777424f3dfa419115741eb0a926227ed6b
  OfflineCPA/src/Application/Ledger/AddAccount.cs: 7866cd97b582c0971619fa25ae6aab6bb580d0ae
  OfflineCPA/src/Application/Ledger/PostOpeningBalances.cs: 5874047f07023aa648ea1aea74af3e62527a1ae8
  OfflineCPA/src/Backend/Endpoints/OpeningBalanceEndpoints.cs: 9ce869beb0856d63f7fb742ddaf33798997430c3
  OfflineCPA/frontend/src/features/ledger/format.ts: e0ad9f3f0804a943191cdd125963a9e78e079571
  OfflineCPA/src/Application/Ledger/RegisterSearch.cs: 84b6d48b23f65f220d43247dc4548901db6663f8
  OfflineCPA/src/Application/Ledger/BookPeriods.cs: a648cfadb80eea1cebf569b6daf37a753dbe9ddd
  OfflineCPA/tests/TrueBalance.Tests/Sqlite/PostingOnNewBooksHttpTests.cs: 406371c7f4d74d450dd5740b702601471970ed38
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs: 2acbc125af3c0bb70537d24866961e3bf0b47815
  OfflineCPA/tests/TrueBalance.Tests/Ledger/OpeningBalanceTests.cs: e5cdaf34b870944a3a6693d5527eb95bb0dcd398
  OfflineCPA/tests/TrueBalance.Tests/Ledger/JournalReferenceTests.cs: b062ac73f52683703c9a559cd950824da163294a
  OfflineCPA/tests/TrueBalance.Tests/Ledger/RegisterSearchTests.cs: ecd3506024d4c8c9c4f62f4745807de6e335dcb5
  OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs: 225e9f7f80cfc2f35b9735d79cc82121acbfae04
  docs/architecture/modules.md: 3d9497c0c96c00fe368eac6fba2caba23dd4e726
  OfflineCPA/src/Application/Ledger/LedgerReads.cs: 8f9df19a604f5fe49a1ae586e7e4558f63baeb7d
---
# Ledger

The ledger is the double-entry book: draft an entry, post it, reverse it, lock a period, close a calendar year, reopen one period, read account balances, and read one account's register or search posted entries (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L50-L138) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L104).

## Types and files

`JournalEntry` holds the header, an optional source-document reference, postings, and status. `Posting` is one signed line. `Period` is the date window an entry belongs to (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L12-L23) (repo: OfflineCPA/src/Domain/Entities/Posting.cs#L6-L13) (repo: OfflineCPA/src/Domain/Entities/Period.cs#L6-L14). Status is `Draft` (0), `Posted` (1), or `Reversed` (2) (repo: OfflineCPA/src/Domain/Enums/JournalEntryStatus.cs#L3-L8).

`ILedgerStore` is the port: find and add entries, find a period, read balances, append an audit row, and save (repo: OfflineCPA/src/Application/Interfaces/ILedgerStore.cs#L5-L14). `EfLedgerStore` is the Postgres adapter. Balances sum posting amounts on entries whose status is Posted or Reversed (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L8-L40).

## Entry points

Use cases are `CreateDraftEntry`, `PostEntry`, `ReverseEntry`, `LockPeriod`, `CloseYear`, `ReopenPeriod`, and `GetAccountBalances`. Create dispatches domain events and then calls `SaveChanges`. Post, reverse, and lock do the same (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L43-L45) (repo: OfflineCPA/src/Application/Ledger/PostEntry.cs#L29-L30) (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L40-L42) (repo: OfflineCPA/src/Application/Ledger/LockPeriod.cs#L27-L28). `CloseYear` locks each calendar month of one year that is not already locked, after posted debits and credits through 31 December match, and it counts unposted staged rows without posting them (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L43-L99). `ReopenPeriod` opens one locked period only when the caller types `UNLOCK` plus that period's name (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L118-L128).

`CreateDraftEntry` masks the entry memo, each line memo, and the reference, and `ReverseEntry` masks its reason, so no caller can store them raw; `PostStagedRow` skips a second pass because the importer already masked the description (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L33-L41) (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L35-L36).

A reference is optional and at most 100 characters. Blank stores nothing. A reversal copies the original reference and links both ways (`ReversesEntryId` and `ReversedByEntryId`). The general ledger Entry column is always the entry id, and the reference has its own last column, blank when unset (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L121-L130) (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L57-L63) (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L163-L182). `POST /api/ledger/entries` accepts the same optional reference (repo: OfflineCPA/src/Backend/LedgerRequests.cs#L5-L5) (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L20-L20).

Release 2 made three cleanups: `LedgerAction` is the one event list and `ToEventName()` next to it derives every stored or shown string (`LedgerEventType` is deleted; stored audit strings are unchanged, and `VendorPaymentLinked=6`/`VendorPaymentUnlinked=7` cover payment links, see [[vendors]]) (repo: OfflineCPA/src/Domain/Enums/LedgerAction.cs#L1-L30). The dispatcher is injected as `IDomainEventDispatcher` instead of `new` inside the four use cases (repo: OfflineCPA/src/Application/Ledger/IDomainEventDispatcher.cs#L1-L8). `Period.LockedAtUtc` records when locking happened, set from `IClock` at lock time, never `DateTime.UtcNow`; periods locked before Release 2 keep null and read as "Lock time not recorded" (repo: OfflineCPA/src/Domain/Entities/Period.cs#L17-L51). Reopen clears that timestamp and does not change posted entries (repo: OfflineCPA/src/Domain/Entities/Period.cs#L55-L63). The audit table and its append-only trigger are untouched.

Routes stay thin. A ledger rule failure is HTTP 400. A wrong reopen phrase is HTTP 409 and the period stays locked. Until a later prompt there is no auth, so the user id is the constant `local` (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L9-L104):

- `POST /api/ledger/entries`
- `POST /api/ledger/entries/{id}/post`
- `POST /api/ledger/entries/{id}/reverse`
- `POST /api/ledger/periods/{id}/lock`
- `POST /api/ledger/years/{year}/close`
- `POST /api/ledger/periods/{id}/reopen`
- `GET /api/ledger/balances`
- `GET /api/ledger/accounts`
- `POST /api/ledger/accounts` adds one account: a 3 to 6 digit code, a unique name, a type, and a tax line. When the books have a tax map, an income or expense account must have a line, and any line given must be on the map, so no amount drops off the tax-line summary. `GET /api/ledger/tax-lines` lists the choices (repo: OfflineCPA/src/Backend/Endpoints/AccountEndpoints.cs#L19-L27). Names and tax lines that start like a spreadsheet formula are refused, and text is masked before it is saved (repo: OfflineCPA/src/Application/Ledger/AddAccount.cs#L19-L59).
- `GET /api/ledger/accounts/{accountId}/register?from=&to=`
- `GET /api/ledger/entries/search?from=&to=&amount=&memo=&reference=&text=`
- `GET /api/ledger/opening-balances`
- `POST /api/ledger/opening-balances`

`POST /api/ledger/opening-balances` posts one entry dated the day before the books start. Books start on January 1 of the saved tax year. The period for that date is created on first need, and a locked one refuses the entry (repo: OfflineCPA/src/Application/Ledger/PostOpeningBalances.cs#L51-L56). The lines are assets and liabilities plus the chart's seeded equity account: household and sole proprietor use code 3000, an S corporation uses 3100 (Retained Earnings, not 3000 Capital Stock) (repo: OfflineCPA/src/Application/Ledger/PostOpeningBalances.cs#L33-L39). A missing code or an unbalanced set is refused before any row is written (repo: OfflineCPA/src/Application/Ledger/PostOpeningBalances.cs#L47-L49) (repo: OfflineCPA/src/Application/Ledger/PostOpeningBalances.cs#L98-L101). Running it again reverses the earlier opening entry first, which writes the usual reversal audit row, then posts the new one (repo: OfflineCPA/src/Application/Ledger/PostOpeningBalances.cs#L133-L144) (repo: OfflineCPA/src/Backend/Endpoints/OpeningBalanceEndpoints.cs#L28-L45).

`GET /api/ledger/opening-balances` returns the lines of the live opening entry, the one that is posted and neither reversed nor a reversal (repo: OfflineCPA/src/Application/Ledger/PostOpeningBalances.cs#L105-L131) (repo: OfflineCPA/src/Backend/Endpoints/OpeningBalanceEndpoints.cs#L23-L26). The screen loads them before anyone posts again, so a second run keeps the earlier figures. A liability is shown as what is owed, and a minus sign flips the side: an overdrawn bank account posts as a credit (repo: OfflineCPA/frontend/src/features/ledger/format.ts#L241-L290).

`GET /api/ledger/accounts/{accountId}/register` returns date, reference, memo, debit, credit, and a running balance for one account. The running balance starts at the signed sum of every posted or reversed line before `from` (the account balance at the start). With no `from`, that start is zero and every posted line is a row. A positive line is a debit; a negative line is a credit. A reversal row carries `reversesEntryId`, the original entry id. An unknown account is 404 (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L80-L89) (repo: OfflineCPA/src/Application/Ledger/RegisterSearch.cs#L46-L68).

`GET /api/ledger/entries/search` returns posted and reversed entries. Date, amount, memo, and reference are optional and combined. Amount matches a line or its opposite sign. Memo is the entry memo. Reference is `JournalEntries.Reference`, not the memo and not the entry id. `text`, which the Find box sends, matches the memo or the reference, spaces included (repo: OfflineCPA/src/Backend/Endpoints/LedgerEndpoints.cs#L91-L99) (repo: OfflineCPA/src/Application/Ledger/RegisterSearch.cs#L100-L113) (repo: OfflineCPA/src/Infrastructure/Data/EfLedgerStore.cs#L59-L64). Drafts stay out of both reads.

## Book periods

Nothing sets periods up ahead of time. `BookPeriods.ForDateAsync` returns the stored period that covers a date, or stages the calendar month for it, and it is the only place that creates one. It refuses a new period dated on or before the end of the latest locked one, so nothing can be posted behind a lock (repo: OfflineCPA/src/Application/Ledger/BookPeriods.cs#L11-L25). `CloseYear` uses it too: it creates the periods for empty months of the year first, then locks all twelve (repo: OfflineCPA/src/Application/Ledger/YearClose.cs#L62-L74). A draft sent with no period id uses the same rule, which is what the journal screen does (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L28-L35). The month's id comes from its year and month, so two writers cannot store one month twice (repo: OfflineCPA/src/Domain/Entities/Period.cs#L39-L54). `PostingOnNewBooksHttpTests` posts a manual entry and an imported row on a brand-new database (repo: OfflineCPA/tests/TrueBalance.Tests/Sqlite/PostingOnNewBooksHttpTests.cs#L20-L77).

## Invariants and tests

Balance and lock rules are on [[double-entry-invariants]]. The audit row for each event is on [[event-log]].

Behavior tests live in `LedgerTests` (reject unbalanced posts, reversals, locked periods, audit rows) (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L11-L15). `OpeningBalanceTests` posts an opening entry, refuses an unbalanced set, and checks the second run's reversal and audit row on the encrypted SQLite store (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/OpeningBalanceTests.cs#L28-L100), and that three runs leave one live entry with its signs kept (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/OpeningBalanceTests.cs#L144-L172). `JournalReferenceTests` repeats the unbalanced post, the linked reversal plus its audit row, and the locked-period refusal on the encrypted SQLite store, and checks that the general ledger keeps the entry id and adds the reference as its own column (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/JournalReferenceTests.cs#L22-L159). `RegisterSearchTests` reads the register and the search from that same encrypted store, including a reversal link and a reference that is not the memo (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/RegisterSearchTests.cs#L27-L152). Posting into a locked period is still the domain test `Posting_into_a_locked_period_fails_on_post` (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L136-L144). A reversal with a blank reason is refused before any row is written (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L26-L27). Post still refuses an unbalanced decimal total and an entry with fewer than two lines (repo: OfflineCPA/src/Domain/Entities/JournalEntry.cs#L87-L91). Namespace rules live in `LedgerArchitectureTests` (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerArchitectureTests.cs#L22-L108).

## Change it safely

Put a new rule on the entity method, then on the use case that calls it, then on `EfLedgerStore` if the query changes, and add a fact in `LedgerTests`. A new type that touches `JournalEntry`, `Posting`, `Period`, `LedgerAuditRecord`, or `IDomainEvent` must stay in a namespace from the module table (repo: docs/architecture/modules.md#L7-L19). Posted entries are not edited in place. `JournalEntry` has no public property setters (repo: OfflineCPA/tests/TrueBalance.Tests/Ledger/LedgerTests.cs#L65-L73).

## Search filters and reversal date
Entry search also filters by account: any line on that account keeps the whole entry (repo: OfflineCPA/src/Application/Ledger/RegisterSearch.cs#L95-L115). A reversal takes the date the user picks and can't be dated before the entry it reverses (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L28-L42).

Reversing an entry releases every statement row posted to it back to waiting, in the same save, and a reversal entry cannot itself be reversed (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L54-L73).

## Reads that reports and packets use (Release 2)

Reports and the CPA packet read the ledger through `LedgerReads`, the `AuditRowsAsync` and `PeriodViewsAsync` extensions over `ILedgerStore`, so the reports layer never touches the journal, the period or the event log directly and the architecture test holds (repo: OfflineCPA/src/Application/Ledger/LedgerReads.cs#L10-L22).
