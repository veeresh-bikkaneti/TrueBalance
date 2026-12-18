---
checked:
  OfflineCPA/frontend/src/shared/wire-enums.json: e5faa87f0975884e55e8e5014740d5021a9e3476
  OfflineCPA/tests/TrueBalance.Tests/Contract/WireEnumContractTests.cs: 9cafdef1ab1aca032102c9af66ceab3c50289111
  OfflineCPA/src/Application/Imports/ImportUseCases.cs: ebf042aa23c3d06c4bc0876ef6687a4ff6c544f5
  OfflineCPA/src/Application/Interfaces/IStatementImporter.cs: 815216298b5b0524f1ab804254586bce3abc1586
  OfflineCPA/src/Domain/Entities/StagedRow.cs: 91574c6e614ccd01d4f1652519029cbdd8999542
  OfflineCPA/src/Application/Imports/ImportReview.cs: 8b84ca5d00ba5ba8fd5fd628e09499b4fa59fcce
  OfflineCPA/src/Application/Ledger/SplitStagedRow.cs: dba36691ef517d4d44d82041922d76859c0dd49e
  OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs: 7aae563be6acb9cb4bc7c39264c1ffd7d1ba424e
  OfflineCPA/src/Domain/Ledger/RunningBalance.cs: 7a503963374e18376d00fbeebd049f72a72bd08c
  OfflineCPA/src/Domain/Entities/ImportBatch.cs: ed8dea2449750155438c18427a33473863c7f83d
  OfflineCPA/src/Application/Ledger/DiscardStagedBatch.cs: 05d1968589c9e9fbbce4a99cc5316a406f19063e
  OfflineCPA/src/Application/Ledger/PostStagedRow.cs: 27a68a0f529f44aa6c5f05e8f3194de7c8d24210
  OfflineCPA/tests/TrueBalance.Tests/Imports/ImportFlowTests.cs: 8cb8c2d1c61d0424a664f17a6aedbb75630adc45
  OfflineCPA/tests/TrueBalance.Tests/Imports/ImportNoLeakTests.cs: 3ed55fdde2496a9f0351c865179411bacbc413a6
  OfflineCPA/tests/TrueBalance.Tests/Imports/CardBalanceDiscardTests.cs: 57546c1bf1bc6f85b08de4b221693a6d9130a86f
  OfflineCPA/tests/TrueBalance.Tests/Imports/SignLayoutTests.cs: 9221a42ae7ce127a61f1fd2325f093beadf92845
  OfflineCPA/tests/TrueBalance.Tests/Papers/MoneyPathTests.cs: 3735dad2238ef6c6aaaaa64d00bb96b51114cd47
  OfflineCPA/frontend/src/features/imports/SortScreen.tsx: 67db5ed255f8356f4289f754ec796b085cbcdf3c
  OfflineCPA/src/Application/Imports/TransferGuard.cs: 65d4e5d235fb6684869f1065dac7320a6da6bc8d
---
# Statement import

Think of it as a waiting room: a statement file is queued, parsed into staged rows, reviewed, and only then posted to the [[ledger]] one row at a time.

## Flow

A batch goes Queued, then Staged or Failed; a Failed batch can be tried again, and a discarded one returns to Queued. A row starts Pending or Duplicate and ends Posted or Discarded. Batch and row statuses cross the wire as camelCase enum strings (`queued`/`staged`/`failed`, `pending`/`duplicate`/`posted`/`discarded`) under the one API enum policy, held against the shared fixture by `WireEnumContractTests` over HTTP (repo: OfflineCPA/frontend/src/shared/wire-enums.json#L9-L10) (repo: OfflineCPA/tests/TrueBalance.Tests/Contract/WireEnumContractTests.cs#L92-L120); see [[backend-host]].

`QueueImport` records a stored document. `ImportStatement` parses it, masks each description, and stages rows without touching the ledger (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L9-L89). A parse failure marks the batch Failed with a reason that holds no file value (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L45-L63). A bank's CSV column mapping is saved by `SaveCsvProfile` (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L133-L200).

All three importers share `IStatementImporter`; PDF results are marked experimental (repo: OfflineCPA/src/Application/Interfaces/IStatementImporter.cs#L10-L22). Row rules live on the entity (repo: OfflineCPA/src/Domain/Entities/StagedRow.cs#L1-L81).

`GET /api/imports/{batchId}/rows` adds a matched-transfer label when two staged rows are on accounts the user owns, for the same amount, with opposite signs, within five days (repo: OfflineCPA/src/Application/Imports/ImportReview.cs#L55-L110). A split post stays off until the category lines equal the row total, and then it writes one balanced entry (repo: OfflineCPA/src/Application/Ledger/SplitStagedRow.cs#L8-L50) (repo: OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs#L43-L90). Unmatch is remembered only until the app restarts, because that flag is not a column (repo: OfflineCPA/src/Application/Imports/ImportReview.cs#L17-L40).

## Vault

Import and preview refuse with "Unlock the books first." while the vault is locked, and the batch stays Queued (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L35). Importers read a decrypted stream held in memory (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L49-L52). See [[uploads]].

## Sign layouts

A CSV file never decides its own signs. The bank profile holds one of four layouts and a confirmed flag, and `ImportStatement` refuses an unconfirmed CSV batch before parsing it; a layout sent with the request is saved as confirmed (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L99-L123). `SaveCsvProfile` validates and masks the columns and takes any confirmation back (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L133-L200). `PreviewCsvLayout` proposes a layout and writes nothing (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L209-L288).

The running balance is checked in both file orders; any row without a balance, or a file that fits both signs, means not available (repo: OfflineCPA/src/Domain/Ledger/RunningBalance.cs#L5-L32). A failed check makes every row of the batch need review before posting (repo: OfflineCPA/src/Domain/Entities/StagedRow.cs#L60-L72).

## Balance meaning

A balance column counts money available (previous plus amount) or an amount owed (previous minus amount). The meaning is confirmed with the sign layout and saved on the profile, and a later confirmation that omits it keeps the saved one; `FromAccountType` reads a liability account, such as a credit card, as owed (repo: OfflineCPA/src/Domain/Ledger/RunningBalance.cs#L5-L32). When the check fails but the other meaning would pass, the batch reason says so. That is the same arithmetic as reversed signs, so the reason names both (repo: OfflineCPA/src/Domain/Entities/ImportBatch.cs#L38-L52). The preview takes an optional `bankAccountId`; without one it reads the balance as available and says so (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L209-L288).

## Discard and import again

`DiscardStagedBatch` marks every row Discarded, deletes none, and re-queues the batch so the stored document can be imported with a new layout. It refuses while any posted entry from the batch has not been reversed (repo: OfflineCPA/src/Application/Ledger/DiscardStagedBatch.cs#L11-L35). Discarded rows cannot be posted, do not count as duplicates, and are listed only with `?includeDiscarded=true`, without a suggested category (repo: OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs#L38-L54).

## Duplicates

A row is flagged when an earlier batch on the same account has the same date, amount, and match key, built from the masked description. Identical rows inside one file are left alone (repo: OfflineCPA/src/Application/Imports/ImportUseCases.cs#L71-L76).

## Posting

`PostStagedRow` creates one two-line entry, bank account against the chosen category; money in debits the bank. The draft, the post and the row are saved in one call (repo: OfflineCPA/src/Application/Ledger/PostStagedRow.cs#L18-L65). Routes live under `/api/imports` (repo: OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs#L22-L71).

## Tests

`ImportFlowTests` covers signs and decimals, duplicates, single posting, and parse errors (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/ImportFlowTests.cs#L58-L170). `ImportNoLeakTests` runs fake values through the real importers (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/ImportNoLeakTests.cs#L14-L19). They use the EF in-memory provider, so Postgres behavior is not covered.

`CardBalanceDiscardTests` covers balance meaning and discard (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/CardBalanceDiscardTests.cs#L66-L199). `SignLayoutTests` covers the layouts, preview, refusal and balance check (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/SignLayoutTests.cs#L17-L60).

`MoneyPathTests` walks the whole money path end to end over HTTP on the real host: a CSV paper lands in the inbox with the camelCase stages the screen compares, previews, adds to a staged batch, posts every clean row (what Post all does), lands in the bank register, and the trial balance balances (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/MoneyPathTests.cs#L6-L11) (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/MoneyPathTests.cs#L29-L29).

## Parser limits

A PDF line with two trailing numbers is read as amount, then balance. The preview still starts from a guess: a negative debit is a reversal only when the same file also has positive debits, unless the balance says otherwise. An OFX file with more than one account statement is refused.

## Screen

Step 5 is "Sort and post". It lists the batches waiting in the books and opens one. An open batch shows its line count and date range, can set one category on every money-out line that has none (deposits are picked by hand), and can "Post all ready": it first says how many lines, how much money out and how much money in, and posts only after "Yes, post them". Duplicates, unreviewed rows, splits and transfer matches are left for a person. With no balance column, the estimated balance starts from the bank account's register. A CSV that is not staged yet shows "This bank's file layout is new": date, description and amount (or debit and credit), plus "Money out shows as" a minus sign or a plus sign. "Preview the layout" calls the preview route with no bank name in the address, so the name stays off the URL. The controls then take the layout the preview read, so the import uses the same sign as the rows shown, and a failed balance check blocks the import. "Looks right, remember it" saves the profile only after that preview succeeds, then imports the batch. Each staged row shows the date, the masked description, a category from the ledger balances, the amount and the running balance. A duplicate stays unposted until "Post anyway". Discard asks first and hides once any row is posted. The server's error text sits next to the action that failed, and "Unlock the books first." links to step 2. The note under the table says a posted entry can't be edited, and a correction adds a reversing entry. With no batch waiting, the screen names the Paper inbox as the step that fills the list, because a paper only becomes a batch when it is checked and Added there; the old text pointed at step 3, which is where the papers already were (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L431-L439). The privacy check that runs before this screen is [[privacy-check]].

## Change it safely

Mask any new text field before it is stored or logged ([[pii-masking]]). A new format is one more `IStatementImporter` ([[uploads]]).

## A transfer reaches the books once
The second side of a transfer is refused, and can be matched to the first entry without writing a new one. A side already filed somewhere else also blocks, until the user says these are two payments. Reversed entries don't count (repo: OfflineCPA/src/Application/Imports/TransferGuard.cs#L24-L90).

A released row loses its entry and category and is flagged as a duplicate again if an earlier batch holds the same date, amount and text (repo: OfflineCPA/src/Domain/Entities/StagedRow.cs#L74-L82).


## Words on the screen

The preview shows the direction as money in or money out, while the stored layout value stays the code name the parser uses (repo: OfflineCPA/frontend/src/features/imports/SortScreen.tsx#L45-L60).
