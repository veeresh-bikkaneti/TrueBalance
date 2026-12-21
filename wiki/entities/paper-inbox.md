---
checked:
  OfflineCPA/src/Application/Papers/Ports/IPaperReader.cs: 61e3897ab9d8cbe88939906ba30fb0e17d4e9668
  OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs: 10c8a82e620451760b4ca7ea2e7f90c5a4760b2a
  OfflineCPA/src/Application/Papers/Model/PaperModel.cs: 12df1a9279fb440fc5417106a9049bb8c50de206
  OfflineCPA/src/Infrastructure/Papers/Readers/PaperReaderGuard.cs: f5c839272c3e3539685f39f7786b517e0f26823d
  OfflineCPA/src/Infrastructure/Papers/Readers/ReaderStatementImporter.cs: eeef6674485033a8311fd0f18f460b4b51c898f4
  OfflineCPA/frontend/src/features/papers/PapersScreen.tsx: f5ab9cc788689235cd84d5dc2df377246088a8a6
  OfflineCPA/tests/TrueBalance.Tests/Papers/PaperPreviewRouteTests.cs: d33d3924d80437be33b70df5c3b89a97f94d536e
  OfflineCPA/src/Application/Papers/PaperUseCases.cs: 5f33eb1e7042001a15004c1463682dda70b5685d
  OfflineCPA/tests/TrueBalance.Tests/Papers/DuplicateInboxTests.cs: 6e0ea49817dfb5fefeae9dd4fbaa32e02025f675
  OfflineCPA/src/Application/Papers/PaperTemplateMap.cs: 315d3993f1145b714edda4d5b5d16aa2771aa134
  OfflineCPA/src/Infrastructure/Papers/Kinds/StatementKind.cs: 49e2bf2004ad597c00e4a5194e46c2b5a7dde7f2
  OfflineCPA/src/Domain/Entities/PaperTemplate.cs: 660357cff25bf64cf3d6e8b109774ef97706c0a0
  OfflineCPA/src/Application/Papers/PapersFingerprint.cs: d01a6844498056be253b31acd2627138bd9aa9bd
  OfflineCPA/src/Application/Papers/MapGuesser.cs: 4b0da720b8ba0d2494f760fabe9a2c938cc3c932
  OfflineCPA/src/Infrastructure/Papers/Kinds/StatementImportDestination.cs: c7cf5d8736e5531d726066390cbb88d774cec83a
  OfflineCPA/src/Backend/Endpoints/PaperEndpoints.cs: f0df2286295397fa5e94c11ce3411b9d8fcb0cc9
  OfflineCPA/src/Backend/Endpoints/TemplateEndpoints.cs: 89ed292b0a483e66d6cbd4e04faa5bf68d728a17
  OfflineCPA/frontend/src/features/papers/route.tsx: 78c9e9a1579666bc7746ecf375a327cfd7b3a449
  OfflineCPA/tests/TrueBalance.Tests/Papers/PaperPipelineTests.cs: 40f93de2a54e7e150d4854ef8aa12c9576c73242
  OfflineCPA/frontend/src/features/papers/api.ts: da739c66667756ffb4cb76618583f63d386f37f2
  OfflineCPA/frontend/src/features/papers/PapersScreen.test.tsx: 33eec8bf7ae65d1e97aefe458fa9286d126ccdf1
  OfflineCPA/frontend/src/features/papers/papers.css: b0d63fa78277f05f41918795f4ac7f8173b64773
  OfflineCPA/frontend/src/shared/postYear.ts: 9608fc35e94451b6b14e049706ed4c819af95711
  OfflineCPA/src/Domain/Entities/PaperRecord.cs: 71dfbe00bc02d97179f625a0d5d6e237dca22aa2
  OfflineCPA/src/Application/Papers/InboxRule.cs: c88b1917f497606e4bea18446aad0e5a686fabe0
  OfflineCPA/src/Application/Papers/PaperAddChecks.cs: 6ed00d2dd6edab1e0e7c4d4e4d38d977d0c54f47
  OfflineCPA/tests/TrueBalance.Tests/Papers/AddChecksAtReviewRouteTests.cs: 0d8f7fd775e232992811ad01496fe7c31678feb8
  OfflineCPA/tests/TrueBalance.Tests/Papers/RealWorldLayouts/RealWorldLayoutPackTests.cs: 008a7d1913923ee2618e0147cf6956806eaeb369
  OfflineCPA/src/Infrastructure/Papers/Readers/PdfPaperReader.cs: e81a8c0789c1bea363e8a2314bb6f9f88e330165
  OfflineCPA/src/Infrastructure/Papers/Readers/CsvPaperReader.cs: dc504feb4cfe4ce2356ce910934cc833b1d838d8
---

# Paper inbox

The paper inbox turns a dropped file into typed records through one pipeline with four layers: format readers, kind detectors, templates, and kinds. Each layer is an interface in Application with adapters in Infrastructure, registered through `IAdapterModule`, so the next slice adds kinds without touching the pipeline (repo: OfflineCPA/src/Application/Papers/Ports/IPaperReader.cs#L8-L20) (repo: OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs#L30-L60).

## The neutral document model

`PaperDocument(Format, Lines, Tables, Warnings)` carries no raw bytes and no path; every text is masked before the model is stored or shown (repo: OfflineCPA/src/Application/Papers/Model/PaperModel.cs#L5-L20). A `PaperTable` has `Headers` and rows of `PaperCell`s, each with its page, row and column. Header lines (statement period, opening balance) stay as `Lines`.

## Readers

One `IPaperReader` per format, chosen by extension and checked against first bytes: PDF (PdfPig, 50-page cap, scanned PDFs stop with "This PDF is a scan. Reading scans comes later."), Word `.docx` (DocumentFormat.OpenXml 3.5.1, MIT [High 2/2]; zip pre-check ≤200 entries / ≤50 MB, `.docm`/`.doc` refused, main part only, no external relationships), saved web page (AngleSharp 1.11.0, MIT [High 2/2]; no loader, so nothing is fetched or run), text (lines plus a fixed-width guess at ≥5 shared gaps), CSV and OFX/QFX (the moved parsers). Every reader keeps the 20 MB cap and a 30-second cancellation, and errors name a page or row only (repo: OfflineCPA/src/Infrastructure/Papers/Readers/PaperReaderGuard.cs#L1-L30). The legacy `IStatementImporter` consumers keep working through `ReaderStatementImporter`, one adapter per format over the readers (repo: OfflineCPA/src/Infrastructure/Papers/Readers/ReaderStatementImporter.cs#L14-L40).

## Mask before saving

`IngestPapers` stores the file through the existing vault upload path, reads it, then runs `IPiiMasker` over every line, table header and cell before anything is stored; only the masked model's JSON sits on the `PaperRecord`. BG-151 made this the one masking rule: the preview API answers the stored masked model, so labeled account suffixes never reach the wire raw, and the browser runs no second regex of its own (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L68-L69) (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/PaperPreviewRouteTests.cs#L61-L83). Originals stay sealed in the vault (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L46-L132). A file whose content matches an earlier inbox paper is still stored and read, but flagged before anyone builds a second batch from it: each upload is hashed (SHA-256) and compared against the stored content of every earlier paper, papers from the same call are compared by the hash taken at ingest, and a match sets Status `Duplicate` with an ErrorMessage naming the earliest earlier file (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L58-L62) (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L75-L76) (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L122-L127) (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L137-L163). `DuplicateInboxTests` holds the flag (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/DuplicateInboxTests.cs#L21-L25). The stored masked model writes the same camelCase enum names the wire uses and still reads models stored with the old PascalCase names, because enum reads are case-insensitive (repo: OfflineCPA/src/Application/Papers/PaperTemplateMap.cs#L100-L107); the wire contract itself is on [[backend-host]].

## Kinds and detectors

`IPaperKind` has an id, display name, field list, a rule-based `Score` (0–100 plus evidence sentences that hold no values), `BuildRecords`, `Check`, and a default `AddLabel(count)` for the check screen's primary button. The statement kind ships; M6 adds the trip log, expense report and receipt kinds, each in its own folder with one line in `KindsModule` (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementKind.cs#L12-L40). Detectors are rules, never AI; the person always confirms. Statement checks: balance adds up (via `RunningBalance`), every line read, already in your books (flagged, never dropped). See [[trips-and-expenses]] for the M6 kinds.

## Templates

`PaperTemplate` (id, person-typed name, kind, format, SHA-256 layout fingerprint over format + column count + normalized headers, field map JSON, options JSON, times/last used, `LayoutConfirmed` set only by a person) replaces `CsvMappingProfile`; one migration per store copies every profile into a statement template and drops the old table (repo: OfflineCPA/src/Domain/Entities/PaperTemplate.cs#L1-L27) (repo: OfflineCPA/src/Application/Papers/PapersFingerprint.cs#L1-L30). The next paper with the same fingerprint skips the layout step. `MapGuesser` pre-selects columns by matching whole header words and phrases (never substrings); a guess is only a guess (repo: OfflineCPA/src/Application/Papers/MapGuesser.cs#L29-L80).

## Destination and API

Confirmed statement records become an import batch through the existing import store, so Sort and post works unchanged (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementImportDestination.cs#L12-L30). Routes (all behind the launch-token lock, masked text only, "Unlock the books first." while locked): `POST /api/papers`, `GET /api/papers`, `GET /api/papers/{id}/preview`, `POST /api/papers/{id}/kind`, `POST /api/papers/{id}/template`, `GET /api/papers/{id}/review`, `POST /api/papers/{id}/add`, and `GET/PUT/DELETE /api/templates` (repo: OfflineCPA/src/Backend/Endpoints/PaperEndpoints.cs#L20-L50) (repo: OfflineCPA/src/Backend/Endpoints/TemplateEndpoints.cs#L1-L54). The old `PUT /api/imports/profiles` route is gone. None of these lambdas is `async` around `RunAsync`: an `async` one returns `Task<Task<IResult>>`, which ASP.NET serializes as `{"result":{},"status":5,...}` instead of the rows, and that is how the preview route once answered every card click (repo: OfflineCPA/src/Backend/Endpoints/PaperEndpoints.cs#L67-L73). `PaperPreviewRouteTests` holds that shape: one test GETs the preview of a real uploaded paper and asserts rows come back, and one walks every mapped GET route on the real host with a paper and a batch in place and fails if any 200 answer carries a `result` property (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/PaperPreviewRouteTests.cs#L37-L58) (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/PaperPreviewRouteTests.cs#L140-L169).

## Frontend

The modern app window (left menu, title bar with offline and lock chips) is in [[frontend-shell]]; the look is `docs/design/app-theme.md`. The inbox, what-is-it, layout and check screens live in `OfflineCPA/frontend/src/features/papers/`, the Templates screen under Setup in `features/templates/` (repo: OfflineCPA/frontend/src/features/papers/route.tsx#L1-L15).

## Tests

`Papers/Readers` (33 tests: each reader, byte-mismatch refusals, scan message, zip limits, no-loader HTML), `Papers/Templates` (fingerprint, guesser, stores, both-store migration), `Papers/PaperPipelineTests` (detector scores, masking, template match skipping layout, balance/duplicate checks, Add creating the batch) (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/PaperPipelineTests.cs#L1-L40). Frontend: `PapersScreen.test.tsx`, `TemplatesScreen.test.tsx`, `Shell.test.tsx`.

### Real-world layout pack (A3)

`Papers/RealWorldLayouts` runs the real readers, the real `MapGuesser` and the real value parsers over seventeen made-up layouts, so "does intake read a layout it has never seen" is answered by a run: eight statement CSVs with different header words, date orders, amount layouts, a preamble, a trailing totals row and quoted commas, one OFX and one QFX, two text-layer PDFs, one scanned PDF, two trip logs and two expense reports (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/RealWorldLayouts/RealWorldLayoutPackTests.cs#L1-L40). Eight read with no field fixed by a person; a card export needs the amount sign rule and a plural header needs both amount columns picked; five fail, and each failure keeps its gap id in a skipped test (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/RealWorldLayouts/RealWorldLayoutPackTests.cs#L300-L340). The failures, reported in `docs/audit/roadmap-audit-2026-12.md` and not fixed there: a preamble above the header leaves the CSV with no headers (BG-213), a PDF position table carries no header row so no column resolves (BG-214), a trailing totals row becomes a record with no readable date (BG-215), a saved template can be renamed or deleted but not corrected (BG-216), the guesser's word lists are singular so "Withdrawals" and "Deposits" never match (BG-217), and a Debit/Credit statement cannot save a template because the kind marks `amount` as needed (BG-218) (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L328-L331) (repo: OfflineCPA/src/Infrastructure/Papers/Readers/PdfPaperReader.cs#L130).


## Change it safely

New formats go in a new reader plus one `ReaderStatementImporter` registration; new kinds in a new folder under `Infrastructure/Papers/Kinds` with one line in `KindsModule`. Never store or echo unmasked text, and never let a file decide its own layout — `LayoutConfirmed` is set by a person only.

## Readable stages

The screen never trusts a list to be on the payload: `normalisePreview` and `normaliseReview` fill every list at the API boundary, so a preview with no suggestions or no table still draws instead of throwing during render (repo: OfflineCPA/frontend/src/features/papers/api.ts#L1-L140) (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L108-L120). A test opens every card in the inbox, and again with a list left out (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.test.tsx#L1-L60). Every stage of the bar carries its name as text, so the bar is not colour alone, and the amount layout picker shows words while the stored code name sent to the API is unchanged (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L293-L303).

## Round 5 screen fixes (BG-196, BG-199, BG-200)

Opening another paper starts the review clean: `openPaper` clears the bank-account pick, so a card statement never inherits the account chosen on the bank statement before it and Add is off until the person picks again (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L151-L165). Every cell that holds paper text wraps, so a 700-character description cannot stretch the preview sheet to one long row (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L525-L537) (repo: OfflineCPA/frontend/src/features/papers/papers.css#L54-L62). The account list is read when the review opens, and a failed read now offers its own "Load your accounts again" control instead of leaving Add off (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L729-L742). `PapersScreen.test.tsx` holds all three: opens a second paper with no bank account picked and Add off, gives the preview cell a wrap rule, keeps Add off and reloads the list from the review (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.test.tsx#L444-L478).

## Round 6: the year notice on the check screen (BG-202 / F1)

A row whose date falls outside the books' tax year says so before Add, in the same words the journal form and Sort use: `This posts to 2025` (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L265-L282). The sentence comes from one shared helper, `yearOutsideBookYear`, which reads the four-digit year out of an ISO date or a paper's own `01/02/2026` style, so all three screens agree (repo: OfflineCPA/frontend/src/shared/postYear.ts). Add then asks one confirm that names the count, `2 rows post to 2025`, and nothing is added until the person answers (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L763-L800). Rows on a mileage log that were left out do not count towards that phrase. The notice sits in the row's first cell (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L682-L686). A locked year still refuses the Add with the server's lock sentence, because `AddPaper` runs the year-lock guard before anything stages (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L396-L399). `PapersScreen.test.tsx` holds the screen half: says which rows post to an earlier year and names the count before Add (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.test.tsx#L189-L224).

## Round 8: the review judges the kept pick (BG-208)

Re-opening the same paper keeps the bank-account pick, and since BG-186 the check screen's review is what decides whether Add is on, so the kept pick has to travel with the review request or the screen shows an account while Add stays off. `openPaper` now records `keepsPick` from the `lastOpened` ref, clears the pick only when a different paper opens, and sends the kept account as `bankAccountId` to `reviewPaper` for the same paper (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L162-L189). The same rule holds for the two other paths that reach the check screen with a pick already on screen: `confirmKind` and `saveAndReview` pass the pick too (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L205-L240). A cleared pick sends nothing, so a fresh paper still answers with Add's own sentence and stays off (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L744-L765). `PapersScreen.test.tsx keeps the bank account pick and Add on when the same paper is opened again` answers the review route the way the server does, with `refusal` set when no `bankAccountId` arrives and null when the kept one arrives, and holds pick, Add-on and no refusal sentence after Back to inbox and a re-open; the BG-199 card-paper test still holds the other direction (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.test.tsx#L505-L578).

## Left out on purpose (BG-179 backend half)
A paper the person leaves out on purpose now carries that decision on the record, not on the screen: `PaperRecord.LeftOutOnPurpose` (repo: OfflineCPA/src/Domain/Entities/PaperRecord.cs#L41-L47). `InboxRule.IsUnimported` reads it, so a left-out paper counts as handled everywhere the one rule is used — Home readiness, the reports readiness and the year close (repo: OfflineCPA/src/Application/Papers/InboxRule.cs#L1-L19). `POST /api/papers/{id}/left-out` with `{ "leftOut": true }` stores the flag and returns it, and the inbox row carries `leftOutOnPurpose` so the screen can show it (repo: OfflineCPA/src/Backend/Endpoints/PaperEndpoints.cs#L88-L101) (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L200-L250). Add refuses a paper whose ready stage is already Done, so the API cannot stage the same rows twice (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L400-L412).

BG-186 (decision 11) closes the last gap on the check screen: every check Add runs lives in one validator, `PaperAddChecks`, and both `AddPaper` and the review route call it, so the screen never shows a paper Ready that Add would refuse (repo: OfflineCPA/src/Application/Papers/PaperAddChecks.cs#L1-L49). It covers the duplicate flag, an already-added paper, a paper still in an earlier stage, the year lock (asked through `FindLockedThroughAsync` and answered as a sentence), then the kind's own check; a kind returns only what the person cannot fix by typing on that screen, which is why the statement's missing bank account is there and a trip's missing business purpose is not (repo: OfflineCPA/src/Application/Papers/Ports/IPaperKind.cs#L68-L78) (repo: OfflineCPA/src/Infrastructure/Papers/Kinds/StatementKind.cs#L108-L118). `GET /api/papers/{id}/review` takes the bank account picked on screen as `bankAccountId` and returns the sentence as `refusal`, null when Add would go ahead (repo: OfflineCPA/src/Backend/Endpoints/PaperEndpoints.cs#L88-L95) (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L35-L44) (repo: OfflineCPA/src/Application/Papers/PaperUseCases.cs#L368-L378). The screen shows that sentence and keeps Add off while it is set, and asks the review again when the account is picked so the server, not the screen, decides (repo: OfflineCPA/frontend/src/features/papers/PapersScreen.tsx#L741-L760) (repo: OfflineCPA/frontend/src/features/papers/api.ts#L104-L120). `AddChecksAtReviewRouteTests.Review_names_the_sentence_Add_would_give_so_the_paper_never_shows_Ready` holds both directions on the real host: a statement with no account is refused at review word for word as Add refuses it and stages nothing, and the same paper with an account picked is Ready and adds (repo: OfflineCPA/tests/TrueBalance.Tests/Papers/AddChecksAtReviewRouteTests.cs#L33-L75).

