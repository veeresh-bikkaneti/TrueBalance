---
checked:
  OfflineCPA/frontend/src/shared/wire-enums.json: e17f26537f400173558e1f14f3c6498a24972583
  OfflineCPA/tests/TrueBalance.Tests/Contract/WireEnumContractTests.cs: 310c49927b97dd9c2e13c4393d473672cb50015a
  OfflineCPA/src/Application/Imports/ImportUseCases.cs: 03b41630dc010c0f1540af9f026c93e5a0e5b725
  OfflineCPA/src/Infrastructure/Data/EfImportStore.cs: f32464ef95fe11ec59c861cfb3c68e76e9854a60
  OfflineCPA/src/Application/Interfaces/IStatementImporter.cs: 511750d7c5bd04c9e7b888593db164744b4d3037
  OfflineCPA/src/Domain/Entities/StagedRow.cs: fb4e163c021c4a4943ca447903f65e2e8edfac43
  OfflineCPA/src/Application/Imports/ImportReview.cs: a135355379a3aa6df455600cd19ff17592b2132c
  OfflineCPA/src/Application/Ledger/SplitStagedRow.cs: 5d21f42072379b5df336474c7e4734d68f64c79f
  OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs: 16fc92b767452ba8ca96a20c13e392636364548f
  OfflineCPA/src/Infrastructure/Papers/Kinds/StatementKind.cs: 624248acceb20f675cb1a8ec84ffb695122bbc46
  OfflineCPA/src/Infrastructure/Papers/Kinds/StatementImportDestination.cs: 9e518316b5ee7f5e9383d6770739d8659743e384
  OfflineCPA/src/Domain/Ledger/RunningBalance.cs: 49fb6c8edb990248229b6d9bd0b64f6286167daa
  OfflineCPA/src/Domain/Entities/ImportBatch.cs: 8485a51ccb473c0970bd2448a858c552ca9e4993
  OfflineCPA/src/Application/Ledger/DiscardStagedBatch.cs: ca7a70a5865e541295f4a2fe47e2f458488a3fa5
  OfflineCPA/src/Application/Ledger/PostStagedRow.cs: 8d581f121d02ecbeb7cb33db804524233efe83a5
  OfflineCPA/tests/TrueBalance.Tests/Imports/ImportFlowTests.cs: 8863d54bca6d7ba1c35198480259b82767ec1f32
  OfflineCPA/tests/TrueBalance.Tests/Imports/ImportNoLeakTests.cs: 3ed55fdde2496a9f0351c865179411bacbc413a6
  OfflineCPA/tests/TrueBalance.Tests/Imports/CardBalanceDiscardTests.cs: 798c93df47fc8201b7dfb63874716ef802c56621
  OfflineCPA/tests/TrueBalance.Tests/Imports/SignLayoutTests.cs: f71e226d028492f9c5a08789949132aaa9d0f9d2
  OfflineCPA/tests/TrueBalance.Tests/Papers/MoneyPathTests.cs: 2666aeb57303ded0493f83a9d10d72f16588311e
  OfflineCPA/src/Infrastructure/Papers/Readers/ReaderStatementImporter.cs: 1d18fc0159735f1af9420e3ecec56e29fb8797fa
  OfflineCPA/frontend/src/features/imports/SortScreen.tsx: cb8c88b7d2810feca2de01ad954ef829267d6215
  OfflineCPA/src/Application/Imports/TransferGuard.cs: 41f18adfb4bbd5de3bb44d4d10ef1b6467be26a9
  OfflineCPA/src/Application/Expenses/ExpenseMatcher.cs: 943d147715b2bccf3d8c58c7351824a2fd040bd0
  OfflineCPA/src/Application/Vendors/VendorUseCases.cs: e9f16d013e5eb41bc0a8d23ed57ce125122161c0
  OfflineCPA/frontend/src/features/imports/imports.css: 3a6c0a568f06fba5cdc96101b3ec0abbef326d86
  OfflineCPA/frontend/src/features/imports/SortScreen.test.tsx: 9f739c99ad1ff5169f279aa848bacfdc39c641a5
  OfflineCPA/src/Application/Reports/BuildReport.cs: 724ef6d8903d86c2cc7c89a6e4c56f1cd8b05be0
  OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs: e1ac1566e981004ddd893155086f8f204956267e
  OfflineCPA/frontend/src/shared/inboxRule.ts: 934b6cffd0623c4f765d0bd18f9c291a584530c9
  OfflineCPA/src/Domain/Ledger/SignReader.cs: 5c4be32d8c49b2c40e49421bac767738f8efefdf
  OfflineCPA/tests/TrueBalance.Tests/Imports/BatchFileNameRouteTests.cs: 0a361b4c3617ae01a62212982e42828bd381f360
---
# Statement import

Think of it as a waiting room: a statement file is queued, parsed into staged rows, reviewed, and only then posted to the [[ledger]] one row at a time.

## Flow

A batch goes Queued, then Staged or Failed; a Failed batch can be tried again, and a discarded one returns to Queued. A row starts Pending or Duplicate and ends Posted or Discarded. Batch and row statuses cross the wire as camelCase enum strings (`queued`/`staged`/`failed`, `pending`/`duplicate`/`posted`/`discarded`) under the one API enum policy, held against the shared fixture by `WireEnumContractTests` over HTTP (repo: OfflineCPA/frontend/src/shared/wire-enums.json#L9-L10) (repo: OfflineCPA/tests/TrueBalance.Tests/Contract/WireEnumContractTests.cs#L92-L120); see [[backend-host]].

`QueueImport` records a stored document. `ImportStatement` parses it, masks each description, and stages rows without touching the ledger (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L10-L98). A parse failure marks the batch Failed with a reason that holds no file value (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L55-L73). A bank's CSV column mapping is saved by `SaveCsvProfile` (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L141-L208).

All three importers share `IStatementImporter`; a PDF needs the same confirmed layout as a CSV, so its rows carry no experimental mark (repo: OfflineCPA/src/Application/Interfaces/IStatementImporter.cs#L10-L25). Row rules live on the entity (repo: OfflineCPA/src/Domain/Entities/StagedRow.cs#L1-L81).

`GET /api/imports/{batchId}/rows` adds a matched-transfer label when two staged rows are on accounts the user owns, for the same amount, with opposite signs, within five days (repo: OfflineCPA/src/Application/Imports/ImportReview.cs#L56-L113). A split post stays off until the category lines equal the row total, and then it writes one balanced entry (repo: OfflineCPA/src/Application/Ledger/SplitStagedRow.cs#L8-L50) (repo: OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs#L44-L92). Unmatch is remembered only until the app restarts, because that flag is not a column (repo: OfflineCPA/src/Application/Imports/ImportReview.cs#L18-L41).

## Vault

Import and preview refuse with "Unlock the books first." while the vault is locked, and the batch stays Queued (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L43). Importers read a decrypted stream held in memory (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L59-L62). See [[uploads]].

## Sign layouts

A CSV or PDF file never decides its own signs. The bank profile holds one of four layouts and a confirmed flag, and `ImportStatement` refuses an unconfirmed CSV or PDF batch before parsing it; a layout sent with the request is saved as confirmed (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L108-L131). `SaveCsvProfile` validates and masks the columns and takes any confirmation back (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L141-L208). `PreviewCsvLayout` proposes a layout and writes nothing (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L217-L284).

A statement can only be added when a bank account is picked, and that is the one statement check the check screen cannot fix by typing, so the paper inbox runs it before Add is offered: the sentence lives once, in `StatementKind.NoBankAccountSentence`, and both the destination's refusal and the review's `refusal` field use it (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementKind.cs#L17-L23) (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementImportDestination.cs#L20-L30). See [[paper-inbox]] for the shared validator.

The running balance is checked in both file orders; lines at the top without a balance are left out, and any later row without one, or a file that fits both signs, means not available (repo: OfflineCPA/src/Domain/Ledger/RunningBalance.cs#L5-L42). A failed check makes every row of the batch need review before posting (repo: OfflineCPA/src/Domain/Entities/StagedRow.cs#L60-L72).

## Balance meaning

A balance column counts money available (previous plus amount) or an amount owed (previous minus amount). The meaning is confirmed with the sign layout and saved on the profile, and a later confirmation that omits it keeps the saved one; `FromAccountType` reads a liability account, such as a credit card, as owed (repo: OfflineCPA/src/Domain/Ledger/RunningBalance.cs#L5-L42). When the check fails but the other meaning would pass, the batch reason says so. That is the same arithmetic as reversed signs, so the reason names both (repo: OfflineCPA/src/Domain/Entities/ImportBatch.cs#L40-L54). The preview takes an optional `bankAccountId`; without one it reads the balance as available and says so (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L217-L284).

## Discard and import again

`DiscardStagedBatch` marks every row Discarded, deletes none, and re-queues the batch so the stored document can be imported with a new layout. It refuses while any posted entry from the batch has not been reversed (repo: OfflineCPA/src/Application/Ledger/DiscardStagedBatch.cs#L14-L67). Discarded rows cannot be posted, do not count as duplicates, and are listed only with `?includeDiscarded=true`, without a suggested category (repo: OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs#L39-L56).

## Duplicates

A row is flagged when an earlier batch on the same account has the same date, amount, and match key, built from the masked description. Identical rows inside one file are left alone (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L85-L90).

## Posting

`PostStagedRow` creates one two-line entry, bank account against the chosen category; money in debits the bank. The draft, the post and the row are saved in one call (repo: OfflineCPA/src/Application/Ledger/PostStagedRow.cs#L19-L70). Routes live under `/api/imports` (repo: OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs#L22-L73).

## Tests

`ImportFlowTests` covers signs and decimals, duplicates, single posting, and parse errors (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/ImportFlowTests.cs#L58-L170). `ImportNoLeakTests` runs fake values through the real importers (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/ImportNoLeakTests.cs#L14-L19). They use the EF in-memory provider, so Postgres behavior is not covered.

`CardBalanceDiscardTests` covers balance meaning and discard (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/CardBalanceDiscardTests.cs#L66-L225). `SignLayoutTests` covers the layouts, preview, refusal and balance check (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/SignLayoutTests.cs#L17-L60).

`MoneyPathTests` walks the whole money path end to end over HTTP on the real host: a CSV paper lands in the inbox with the camelCase stages the screen compares, previews, adds to a staged batch, posts every clean row (what Post all does), lands in the bank register, and the trial balance balances (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/MoneyPathTests.cs#L6-L11) (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/MoneyPathTests.cs#L29-L29).

## Parser limits

A PDF line with two trailing numbers is read as amount, then balance. The preview still starts from a guess: a negative debit is a reversal only when the same file also has positive debits, unless the balance says otherwise. An OFX file with more than one account statement is refused. A PDF with a page or table of dated amounts that was not read is refused, so no row drops out unseen (repo: OfflineCPA/src/Infrastructure/Papers/Readers/ReaderStatementImporter.cs#L40-L55).

## Screen

Step 5 is "Sort and post". It lists the batches waiting in the books and opens one. An open batch shows its line count and date range, can set one category on every money-out line that has none (deposits are picked by hand), and can "Post all ready": it first says how many lines, how much money out and how much money in, and posts only after "Yes, post them". Duplicates, unreviewed rows, splits and transfer matches are left for a person. With no balance column, the estimated balance starts from the bank account's register. A CSV that is not staged yet shows "This bank's file layout is new": date, description and amount (or debit and credit), plus "Money out shows as" a minus sign or a plus sign. "Preview the layout" calls the preview route with no bank name in the address, so the name stays off the URL. The controls then take the layout the preview read, so the import uses the same sign as the rows shown, and a failed balance check blocks the import. "Looks right, remember it" saves the profile only after that preview succeeds, then imports the batch. Each staged row shows the date, the masked description, a category from the ledger balances, the amount and the running balance. A duplicate stays unposted until "Post anyway". Discard asks first and hides once any row is posted. The server's error text sits next to the action that failed, and "Unlock the books first." links to step 2. The note under the table says a posted entry can't be edited, and a correction adds a reversing entry. With no batch waiting, the screen names the Paper inbox as the step that fills the list, because a paper only becomes a batch when it is checked and Added there; the old text pointed at step 3, which is where the papers already were (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L433-L441). The privacy check that runs before this screen is [[privacy-check]].

## Change it safely

Mask any new text field before it is stored or logged ([[pii-masking]]). A new format is one more `IStatementImporter` ([[uploads]]).

## A transfer reaches the books once
The second side of a transfer is refused, and can be matched to the first entry without writing a new one. A side already filed somewhere else also blocks, until the user says these are two payments. Reversed entries don't count (repo: OfflineCPA/src/Application/Imports/TransferGuard.cs#L25-L116).

A card charge reaches the books once, whichever side posts first. Both directions use one rule: the card amount is the expense amount with its sign turned, the dates are within three days, and the payee matches as typed or as either side was stored (repo: OfflineCPA/src/Application/Expenses/ExpenseMatcher.cs#L48-L49). A statement line that repeats a posted expense is refused. An unposted expense whose line already posted is listed as matched, and Post adds nothing; one entry answers for one expense (repo: OfflineCPA/src/Application/Imports/TransferGuard.cs#L85-L87).

A payee that ends in a business word or a legal ending stays readable; other names are masked (repo: OfflineCPA/src/Application/Vendors/VendorUseCases.cs#L164-L167).

A released row loses its entry and category and is flagged as a duplicate again if an earlier batch holds the same date, amount and text (repo: OfflineCPA/src/Domain/Entities/StagedRow.cs#L74-L82).


## Words on the screen

The preview shows the direction as money in or money out, while the stored layout value stays the code name the parser uses (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L46-L61).

## Round 5 screen fixes (BG-196, BG-202)

The sort table wraps every text cell, including the description and the vendor name on a posted row, so a long memo or name cannot stretch the row (repo: OfflineCPA/frontend/src/features/imports/imports.css#L42-L45). A row dated in another year says so before Post: "This posts to 2025", the same notice the journal form gives (BG-183), driven by the books' tax year rather than the computer clock (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L134-L143) (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L646-L655). `SortScreen.test.tsx` covers both (repo: OfflineCPA/frontend/src/features/imports/SortScreen.test.tsx#L805-L843).

## Round 6: a duplicate row is not waiting once its twin posts (BG-205 / F2)

Report warnings count staged rows that still wait for a person. A duplicate row is the same money as an earlier row, so when that twin is already posted the duplicate is in the books and the warning must say nothing about it (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L123-L131). Before this, every duplicate counted as unposted, so a second statement whose date range overlapped the first kept "1 staged statement row(s) have not been posted to the ledger" on Reports and Schedule C long after both registers tied out. `ReportWarningTextRouteTests.Warning_clears_once_every_staged_row_is_posted_or_already_in_the_books` posts the first statement's rows, imports an overlapping statement, and asserts the warning is gone from both reports (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs#L48-L84).

## A discarded batch reads as handled (BG-209)
Discarding a batch puts it back to Queued with `ResetCount` raised, so the batch list used to read it as not read yet. The frontend now reads it through the one inbox rule: `isDiscardedBatch` in `shared/inboxRule.ts`, and Sort and post says "thrown away, nothing waiting" instead (repo: OfflineCPA/frontend/src/shared/inboxRule.ts#L18-L37) (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L38-L63).

## The caption words live in the inbox rule (BG-212)

The batch words a person reads moved out of the Sort screen and into the one inbox rule, beside `isDiscardedBatch`: `BATCH_WORDS` holds the four captions, `batchState` maps a status and reset count onto them, and `batchCaption` prints "CSV, thrown away, nothing waiting" for both surfaces (repo: OfflineCPA/frontend/src/shared/inboxRule.ts#L35-L61). Sort and post reads it instead of keeping its own copy, so the two lists cannot drift again (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L13-L14). This is a rule-location cleanup: the discarded caption already read "thrown away, nothing waiting" and `SortScreen.test.tsx` proved it (repo: OfflineCPA/frontend/src/features/imports/SortScreen.test.tsx#L63-L97).

When there is no running balance to add up, the paper check "Balance adds up" answers `notChecked`, never `passed` (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementKind.cs#L242-L243).

## A repeat line asks before it posts

"Post anyway" opens a modal that names the amount and both accounts and says the purchase will be counted twice (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L931-L958). The server still refuses the post without `AllowDuplicate` (repo: OfflineCPA/src/Domain/Entities/StagedRow.cs#L86-L87).

## Swapped signs are refused (BG-309)

One reader, `SignReader`, asks whether the signs fit the printed balances, and every statement route asks it (repo: OfflineCPA/src/Domain/Ledger/SignReader.cs#L1-L37). When the balances only add up with money in and money out turned around, the import route refuses before it stores rows or the bank's layout (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L77-L79), and Add in the [[paper-inbox]] refuses before it stages anything (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementImportDestination.cs#L32-L35). So a layout saved for a bank is checked against each new file. We don't turn the signs around for the person: a card file filed under a bank account looks the same as a swapped bank file.

With no account picked, nothing is called passed. The check screen says "not checked" (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementKind.cs#L272-L273), and the import preview still says failed when the balances fit neither way.

## A batch keeps its file name (BG-267)

A file that skips the Paper inbox leaves its masked name on the batch, so Sort and post can show it (repo: OfflineCPA/src/Domain/Entities/ImportBatch.cs#L1-L37). With no masker, no name is kept. The same test file checks that the templates list holds every kind of template (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/BatchFileNameRouteTests.cs#L1-L42).

## The confirmed columns are what gets imported (TD-183)

A saved layout belongs to one file format: the profile lookup matches the name and the format (repo: OfflineCPA/src/Infrastructure/Data/EfImportStore.cs#L61-L65). A layout declared for another format is refused with a plain sentence (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L57-L58). The confirm step names every column that will not be imported (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L685-L685), and a Word or HTML file with several tables offers "Table to read" (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L662-L663).
