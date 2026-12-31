# Wiki Log

Append-only chronological record of ingests, queries, and lint passes.
Parse recent entries with: `grep "^## \[" wiki/log.md | tail -5`

## [2026-11-24] init | Scaffolded LLM Wiki structure
- Created immutable `raw/` directory and `wiki/` structure (`index.md`, `log.md`, `overview.md`, `sources/`, `entities/`, `concepts/`, `analyses/`).

## [2026-11-25] ingest | Code map
- Added entity pages for the ledger, uploads, charts, data, the backend host, and the frontend shell.
- Added concept pages for double-entry invariants, the event log, and the PII boundary.
- Each code fact on those pages uses a repo pointer and a checked blob hash.

## [2026-11-26] update | Ports and network gate (prompt 04)
- Added [[network-gate]]: ports in Application, default-deny `LocalNetworkGate`, module-scan adapter registration, `IAiAssist` interface with no implementation.
- Renamed `ILocalFileParser` to `IStatementImporter` and `ISecureUploadStore` to `IDocumentVault`; moved the Excel export behind `IReportExporter`.
- Updated the checked hashes and line anchors on every page that cites `Program.cs`, the upload store, the parser, the architecture tests, or `docs/architecture/modules.md`.

## [2026-11-26] update | PII masking core (prompt 04b)
- Added [[pii-masking]]: domain `PiiPolicy` behind `IPiiMasker`, four local detectors, last-4 plus HMAC token, masked console logs and upload error bodies, id-only transaction references.
- Moved the upload route to `UploadEndpoints`; the folder watcher stores the generated id instead of the name and path.
- Added `docs/privacy/masking-coverage.md` and the no-leak test that gates prompt 05. Refreshed the checked hashes on every page citing changed files.

## [2026-11-26] ingest | Statement import (prompt 05)

## [2026-11-28] update | Ledger use-case masking (PR 54)
- `CreateDraftEntry` and `ReverseEntry` now mask memos themselves, so no caller can skip it; address tokens are fingerprinted over normalized text.

## [2026-11-28] update | Frontend shell (PR 55)
- The app opens to a TrueBalance shell, and each screen registers itself from its own `src/features/<name>/route.tsx`.

## [2026-11-28] update | Wrapped vault data key (PR 56)
- A random data key seals documents and `vault.json` holds it wrapped by the passphrase, so the passphrase can change without re-encrypting documents.

## [2026-11-28] update | Vault recovery code (PR 61)
- A single-use recovery code wraps the same data key, so a forgotten passphrase can be reset.

## [2026-11-28] update | Self-registering endpoint modules (S0.1)
- Route groups implement `IEndpointModule` and are found by the host; the books, transactions and export routes moved out of `Program.cs`, and `wiki_lint.py --refresh` rewrites stale `checked:` hashes.

## [2026-12-14] update | Opening balances, payroll template, tax lines (PR 89)
- Opening balances keep the typed sign and load from the live entry; payroll resolves per chart; account 5630 has no 1120-S line until a source names one.


## [2026-12-17] update | S2 and S4 finished (expense splits, payroll, dark mode, steps)
- Expense splits post one entry with a debit per category through the ledger namespace; payroll records keep gross to net with tests and a mockup; theme text reaches 4.5:1 with a contrast test; axe runs in the frontend job; Escape, step counts, year pickers and screen labels fixed.

## [2026-12-18] analysis | W1 Windows-check blockers closed
- Setup now ends on the passphrase and recovery-code step, with the business name the approved mockup draws and the guard letting the lock route stay reachable; the paper inbox hands the screen total lists and an app-level error boundary keeps one screen's error inside that screen; the build ships every font as a file so the strict CSP allows it; a second launch brings the open window forward; and the version comes from the release tag. Pages touched: [[frontend-shell]], [[paper-inbox]], [[charts-of-accounts]], [[data-and-migrations]], [[windows-app]], [[overview]].

## [2026-12-18] update | SC1b Schedule C council fixes (BG-136 follow-up)
- The Schedule C map now carries the 2026 form labels word for word with the new lines 3, 5 and 6 (seeded account 4100 Other Income), a draft headline while any account is unmapped, a payroll warning when line 26 has wages but line 23 is empty, preparer notes under lines 1/4/9/13/24b/26/27a, the 50% meals math with the 80% DOT note, a plain tie-out sentence, excluded categories each showing an amount or none found, and a Pub 583 records footer; mockup rev 4 and the screen match. Pages touched: [[tax-maps]], [[charts-of-accounts]], [[frontend-shell]].

## [2026-12-19] update | PR 161 review notes: kind-based excluded list and the SCHC-NONE tie-out step
- Balance-sheet accounts now carry an explicit kind set by the seeded chart (AccountKind, Account.Kind, migration in both providers, seeder parsing; no name matching), the excluded list shows 14 kind rows with only fixed-asset debits as equipment and loan rows only for loans, owner draws and contributions are two rows, and the tie-out takes out SCHC-NONE income and expense accounts with those accounts listed, difference still 0.00; mockup rev 5 and the screen match. Pages touched: [[tax-maps]], [[charts-of-accounts]], [[data-and-migrations]], [[frontend-shell]].

## [2026-12-19] update | W1d finish: backend closes the PR 162 gaps (BG-150..BG-154, BG-157)
- BG-153: the backend report emits the cash-basis unpaid warning (open payable or receivable by kind or name) on Schedule C and the P&L and keeps the readiness a Draft; BG-154: readiness needs the year locked, no unmapped accounts and no unimported papers (one InboxRule shared with CloseYear, which refuses and names the papers until each is added or left out on purpose via allowUnimportedPapers). BG-151: the masker owns labeled account numbers (acct 4412 style) and values of four digits or fewer keep no readable digits; the browser regex is deleted. BG-150: LockGuardWalkTests walks every write use case for the lock guard. BG-152/BG-157: miles keep at most two decimals, the odometer pair must agree, Money.Validated names no parameter, and one ApiErrors mapper keeps exception types and parameter names off the wire. Pages touched: [[tax-maps]], [[ledger]], [[pii-masking]], [[paper-inbox]], [[trips-and-expenses]], [[double-entry-invariants]].



## [2026-12-20] update | W1j QA round 5 fixes (BG-196..BG-204)
- BG-204: the network sentinel decodes /proc's host-byte-order hex, so 127.0.0.1 (0100007F) and its ::ffff: mapped form no longer count as outbound sockets and the backend check is green again; BG-198: report warnings are app-written and never masked, and Row only counts as a street suffix as a proper noun, so "1 staged statement row(s) have not been posted" reads whole while "742 Savile Row" is still masked; BG-199: opening another paper clears the bank-account pick; BG-197: the mileage log gained a per-trip Delete with a confirm step that shows the lock sentence and leaves the trip; BG-196: every paper-preview cell and the Sort description and vendor cell wrap; BG-200: a failed account read offers its own retry; BG-201: Home reads one item in the singular; BG-202: a prior-year sort row says "This posts to 2025"; BG-203: a negative opening balance is confirmed as a credit balance. Pages touched: [[network-gate]], [[pii-masking]], [[tax-maps]], [[paper-inbox]], [[statement-import]], [[trips-and-expenses]], [[ledger]], [[frontend-shell]].

## [2026-12-20] ingest | QA round 6 fixes (BG-202 preview half, BG-205, BG-206, BG-207)

Four findings from round 6 on main ed93d59, each with a test that fails on that commit: the paper check screen now says "This posts to 2025" on every row outside the books' tax year and Add asks one confirm that names the count ([[paper-inbox]]); a duplicate staged row whose twin is posted no longer counts as unposted in report warnings ([[statement-import]]); Home names the year after a full-year lock ([[frontend-shell]]); the reopen picker opens on the last locked month, the same month its phrase names ([[frontend-shell]]).


## [2026-12-21] ingest | The roadmap as a road you walk, read live from the board
- New page [[roadmap-site]]: `site/roadmap/` is its own npm package (React, Vite, three with react-three-fiber and drei), built into `docs/roadmap/` and linked from the Pages Roadmap tab. A page shell, a scene layer and one small component each for the road, the signposts, the boards, the walker and the camera rig; walk position lives in one store and the input binding feeds it. Nothing is hardcoded: `parseBacklog.ts` reads the Roadmap table and the ticket rows out of `docs/backlog/backlog.md` at runtime, `stops.ts` turns the board plus `content/mission.json` into the ordered stops, and the wording of the mission, the values and the vision is data in that JSON. `prefers-reduced-motion` or no WebGL gets `RoadFallback.tsx`, the same stops as a DOM list. CI gained a `roadmap` job: install, test, build, and fail when the committed build differs from a fresh one. Pages touched: [[roadmap-site]], [[frontend-shell]].


## [2026-12-21] fix | The camera never dips into the road and the plates clear the sign
- [[roadmap-site]]: the reading camera used to park across the road from the walker at only 2.3 over the deck, so at the Chunk 3 stop the deck filled the lower half of the frame and the walker left it. The camera goal is now pure math in `src/scene/camera.ts` with the clamps written down: above the deck (2-4.4 units), a fixed distance band behind the walker (3.5-8.2), and a look point between walker and board so both stay in frame. `tests/camera.test.ts` checks every stop of the real board for all three rules, and the milestone board hangs its plates fully below the sign panel. Shots and the recording re-shot.

## [2026-12-22] feature | The Pages site as one app, live from GitHub
- [[roadmap-site]]: the board, the feature map, the screen demos and the road are now one React app with five entries on one header and one theme. One shared data module reads the board file on main, the releases endpoint and the pulls endpoint — unauthenticated (60 req/hr per IP per GitHub's docs), ETag + sessionStorage with a 15-minute TTL, falling back to the stale entry and then to the copies bundled at build time, and stamps "as of" from whichever source answered. Product view speaks plain words on every page (no ticket IDs, FT- numbers or row counts; the tests assert it); Tech view is the only place IDs, counts and PR links with merge commits render. The old board page is a redirect; the screen demos wear the shared header via docs/shared/site.css + header.js. The stale hand-written Roadmap prose in backlog.md (the "169 of 218" line, the A3 in-progress line, the mermaid) is gone — the pages generate it — and FT-033 records this work.

## [2026-12-22] fix | Roadmap road retold to the owner's order, destination dated
- [[roadmap-site]]: the owner's correction superseded the earlier road order. The road now tells, in order: Values and Mission -> what works today (plain-words features with a benefit line and a drawn screen thumbnail) -> big milestones (one per release, oldest first, each with its real release date and a plain-words highlight) -> what's next (waves worded as goals) -> Vision -> final destination = the tentative date from `targetDate`/`targetLabel` in mission.json, shown as "Tentative: <date>" or "Date to be set", never invented, beside a pace forecast labelled "A forecast, not a promise". Product view shows no ticket IDs, FT- numbers or row counts; the view toggle brings them back in Tech view. The destination panel reveals the vision line and the date word by word, the camera pulls to its max distance there, and a lamp rises when the walker arrives. The build now bundles CHANGELOG.md next to the published page, because the release dates 404ed on Pages. MilestoneBoard.tsx and its ticket plates came off the 3D road; shots and the recording re-shot.

## [2026-12-22] fix | Round 11 QA: stranded card rows, double drop, window title
- [[paper-inbox]]: BG-219 (P0) — a double-submitted statement Add staged two batches because both calls passed the already-added check before either saved; `AddPaper` now serializes per paper, marks added and stages rows in one save, answers a second Add with the existing batch, and re-stages rows for a marked-added paper whose rows are gone (the review drops the refusal and the screen re-enables Add). BG-220 (P1) — `onFiles` single-flights so one drop is one POST, and the duplicate scan finds a `.qfx` paper's stored bytes, so the badge is always set by content hash. Card side gate: fresh-books route test posts the card statement end to end and ties the register to the statement balance at 0.00.
- [[frontend-shell]]: BG-222 (P2) — `document.title` now reads `TrueBalance - <business name>` once books are open and `TrueBalance` alone before setup.

## [2026-12-23] update | R9c privacy, vault, paper card, close screen

- [[pii-masking]] and [[pii-boundary]]: person-name masking, one fingerprint length, no nested token. Corpus precision 100, recall 100.
- [[uploads]] and [[event-log]]: plain-copy sweep, data-key rotation that clears the recovery wrap, audit actions 23 and 24.
- [[data-and-migrations]]: ADR 0012 one EF migration source, and the books header is not plaintext SQLite.
- [[frontend-shell]]: paper card buttons (BG-131) and Close the year leave-out (BG-253).

## [2026-12-23] update | Small-window layout breakpoints
- [[layout-breakpoints]]: 768px tablet cut, 860px nav cut, 44px targets, 14px text floor, and `npm run test:layout`.
- [[frontend-shell]]: the shell points at those cuts.
- Re-read [[paper-inbox]], [[statement-import]], [[roadmap-site]], [[tax-maps]], [[trips-and-expenses]], [[windows-app]] and [[overview]] after the layout edits and refreshed their checked hashes.
- [[vendors]]: the locked-screen "Open my books" link is at least 44px tall.
- [[layout-breakpoints]]: on Node 20 the check turns WebSocket on with `--experimental-websocket`, which is what the CI image needs.

## [2026-12-23] feature | The site explains the product and offers the download honestly
- [[roadmap-site]]: page rewritten for the new addresses, the published/none/unknown release states, the framing math and the controls. The wheel walks no more, which reopens row 12 of the layout audit; the reason and the evidence per issue are in `docs/audit/site-consumer-audit-2026-12.md`.

## [2026-12-26] feature | Freed expenses, honest duplicates, header row picker
- [[paper-inbox]] and [[trips-and-expenses]]: new sections for BG-283, BG-300 and BG-301.

## [2026-12-26] feature | Plain receipts, lines added by hand, a license
- [[paper-inbox]]: new section for BG-280 and BG-286. LICENSE and NOTICE added (TD-077).

## [2026-12-27] fix | Swapped signs are refused on both statement routes
- [[statement-import]]: new section for BG-309. [[paper-inbox]] and [[trips-and-expenses]]: line numbers refreshed.

## [2026-12-27] feature | Cost of goods sold and account kinds
- [[ledger]]: new sections for TD-084 and TD-088. Other pages: line numbers refreshed.

## [2026-12-27] fix | Names, counts and dates that agree (W10 queue)
- [[frontend-shell]] and [[statement-import]]: new sections for BG-147 and BG-267. Other pages: line numbers refreshed.

## [2026-12-27] fix | v1.2.4 test findings (TD-160 to TD-162)
- [[windows-app]]: where the self-test export goes and how the folder is deleted. [[ledger]]: debit and credit on the draft entry route. Other pages: line numbers refreshed.

## [2026-12-28] update | TD-097 migration pairs
- [[data-and-migrations]]: new migrations go in both folders, because the encrypted store only runs its own.

## [2026-12-31] update | W17 lane C platform status
- [[roadmap-site]]: platform counts from the launch rows, a Board section per app, and the Scope baseline lines rewritten by roadmap_counts.py.
