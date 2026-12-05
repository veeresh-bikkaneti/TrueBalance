# TrueBalance slice M5: the paper inbox (readers, kinds, templates, statements) and the modern app shell

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: intake slice 1 of 2 (story S2.2.1 and the new S2.4.1 "Paper inbox", S2.4.2 "Saved templates") | One draft PR | Branch: `feat/m5-paper-inbox`
Token cap: 260k counted | Turn cap: 85 | Estimate: 200k, 65 turns | Helpers: up to 3 cheaper-tier subagents, 14 turns each; no reviewer seat
Depends on: everything through PR 75, on `main` at `867f7f7` or later. Nothing else runs beside this slice.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder, the mockup page or any file outside this repo, and you don't need to. The screen design you need is written out below. Do this one slice only, as one draft PR. Slice M6 (trip logs, expense reports, receipts) builds on what you make, so build the kind and template parts as extension points, not as statement-only code.

## What Veeresh asked for (2026-12-03, his words)

"user should be able to share pdf, words, web, text, csv and truebalance should be able to process them. should be able to digest infomration from bank statements, triplog expense reports. etc., note each of them have their own template."

He then approved a redesigned screen mockup ("needs to be modern"). It is a Windows app window with a left menu, and it replaces the green ledger-paper look and the six-step path. This slice ships that new look for the whole app plus the paper inbox, end to end, for bank and card statements.

## What this slice delivers, end to end

A person opens TrueBalance and sees a modern app window: a left menu (Home, Paper inbox, Ledger, Mileage log, Expenses, Reports, 1099 vendors, then under Setup: Templates, Lock and privacy, Books). In Paper inbox they drop a PDF, Word (.docx), saved web page (.html or .htm), text (.txt), CSV or OFX/QFX file. Each file moves through five stages (Read, Mask, Identify, Layout, Ready). TrueBalance suggests what kind of paper it is, they confirm, they point each field at its column once on a live preview and name that template, then they check the result and press Add. Statement lines land in the existing Sort and post flow. The next statement with the same layout skips the layout step. Nothing goes online, nothing uses AI, and private details are masked before anything is saved.

## Decisions already made (don't reopen them)

- **One pipeline, four layers.** Format readers turn a file into a neutral document model. Kind detectors suggest what the paper is. A template maps the model's columns to the kind's fields. The kind turns mapped rows into typed records, runs its checks, and hands confirmed records to its destination. Each layer is an interface in Application with adapters in Infrastructure, registered through `IAdapterModule`, so M6 adds kinds without touching the pipeline.
- **Neutral document model** (Application, no I/O): `PaperDocument(Format, Pages, Tables, Lines, Warnings)`, where a `PaperTable` has `Headers` (strings) and `Rows` of cells, each cell carrying its text and its source position (page, line or row number, column index). Header lines above a table (statement period, opening balance) stay as `Lines`. No reader keeps raw bytes in the model.
- **Readers, all offline, all capped.** One `IPaperReader` per format, chosen by extension and checked against the file's first bytes (a `.pdf` must start with `%PDF-`, a `.docx` must be a zip with `word/document.xml`; a mismatch is refused with a plain error):
  - PDF: the existing PdfPig code moves behind `IPaperReader` (words grouped into lines, then columns found by x-positions). A PDF with no text layer is reported as "This PDF is a scan. Reading scans comes later." and stops at Read. Cap: 50 pages.
  - Word: `DocumentFormat.OpenXml` (verify the licence and latest stable version on nuget.org and tag both). Reads paragraphs and tables from the main document part only. Refuse `.docm` and `.doc`. Never follow external relationships. Before opening, check the zip: at most 200 entries and 50 MB uncompressed in total, so a zip bomb is refused.
  - Saved web page: `AngleSharp` (verify the licence and version on nuget.org and tag both) with no loader configured, so no script, style, image, frame or link is ever fetched or run. Read `<table>` elements into tables and visible text into lines. TrueBalance never takes a URL: the screen tells people to save the page to their PC first. The HTML is never shown in the window; only the neutral model's plain text is, through React's normal escaping.
  - Text: lines, plus a fixed-width column guess when at least 5 lines share the same gaps.
  - CSV: the existing `CsvStatementImporter` parsing moves behind `IPaperReader` (one table, header row detected).
  - OFX/QFX: the existing `OfxStatementImporter` becomes a reader that yields one table with fixed headers; its template is built in and needs no mapping.
  - Every reader: the existing 20 MB upload cap, a 30-second cancellation, and errors that name the row or page only, never a value.
- **Mask before saving.** The existing privacy check (`IPiiMasker`, the M3 privacy screen and its animation) runs on the neutral model's text before anything is stored or shown. Account numbers, names, street addresses, tax IDs, phone numbers and emails become masked tokens. Originals stay sealed in the existing vault. The preview and every API response carry masked text only.
- **Kinds.** `IPaperKind` has an id, a display name, its field list (name, needed or optional, what it means, value type), a detector, a record builder, its checks and its destination. This slice ships one kind, `statement`, plus a `receipt` stub that M6 fills (listed on the "What is it" screen as "Coming next", disabled). The kind picker also shows a disabled "Tax form" row: "W-2, W-9 and 1099 have their own step."
- **Detectors are rules, never AI.** Each kind scores a document from its shape: a date column, amount columns, a running balance column, header words such as "statement period" or "opening balance". It returns a score from 0 to 100 and short evidence sentences that hold no values from the paper ("A running balance column on the right"). The screen shows the top suggestion with its score as "94% sure" and the evidence list. The person always confirms; a detector never decides alone.
- **Templates replace CSV profiles.** New domain entity `PaperTemplate`: id, the name the person typed, kind id, format, a layout fingerprint, the field map (field name to column index, or a fixed-width range, or "not on this paper"), options (date style, amount layout, debits carry a minus, money-in and money-out markers, balance meaning), times used, last used, and `LayoutConfirmed` (set only by a person, as today). The layout fingerprint is a SHA-256 over the format, the column count and the normalized header labels (trimmed, lower case, digits replaced by `#`), never over values. Migrate every existing `CsvMappingProfile` row into a `statement` template (its `BankName` becomes the template name) in one migration for each store (Postgres and SQLite), then drop the old table in the same migration. Never pre-fill a template name: the field is empty with the placeholder "Your own name for it".
- **Guessing the map.** For a new layout, the template step pre-selects a column for each field from header words (date, posted, description, payee, amount, debit, credit, balance), and the person checks it. A guess is only a guess: the template is saved only when they press "Save template and read".
- **Statement checks.** Balance adds up (opening plus charges minus payments equals closing, when the paper or the balance column gives them), every line read (lines with a date and an amount against lines turned into records), and already in your books (the existing duplicate match). A check that fails shows as a warning with what to do; it never silently drops a row.
- **Destination.** Confirmed statement records become an import batch through the existing import use cases, so Sort and post works unchanged. The paper inbox links to it.
- **Money.** `decimal` everywhere; amounts parsed with the invariant culture and the template's options; the existing TEXT storage on SQLite stays.
- **The new look.** Use the design spec below for the whole app: new tokens and fonts in `src/shared/theme.css`, the app window shell with the left menu, and the existing screens (Home, Set up books, Lock them, Privacy check, Sort and post, 1099 vendors) moved onto the new tokens and components. Keep each screen's behaviour and tests; change only its look and where it sits in the menu. First-run order still holds: until books are set up the window opens on Set up books, and while the books are locked it opens on Lock and privacy, as today.

## Design spec (approved mockup, written out)

- **Window.** A title bar row (app mark, "TrueBalance", the business name and books year in muted text, then on the right two status chips: a green dot with "Offline · 0 network calls" and the lock state "Books unlocked" or "Books locked"). Under it, a 212px left menu and the work canvas. Below 860px wide the left menu folds into a menu button.
- **Left menu.** Icon plus label per item, current item on an accent-tinted pill, a count badge on Paper inbox for papers that need the person. A small "Setup" group label above Templates, Lock and privacy, Books. Icons are inline SVG drawn in the repo (simple strokes, `currentColor`), no icon font and no downloaded art.
- **Canvas.** A row of step pills for multi-step flows (number in a circle; done steps show a check on green; the current step has an accent ring), a page heading in the display face with a one-line explanation under it, the screen body, and a sticky action bar at the bottom (Back as a quiet button on the left, keyboard hints and the one primary button on the right).
- **Paper inbox screen.** A drop zone (dashed border, upload icon in an accent-tinted square, "Drop files here", "Or press Ctrl O. Web links are never opened: save the page to your PC first, then drop the file.", format chips `.pdf .docx .html .txt .csv .ofx .qfx` and a dashed "photos, later" chip, a "Choose files" button). Filter chips: All, Needs you, Ready, Can't read, with counts. A file list: a small coloured file-type tag (PDF red, CSV green, DOCX accent, HTML teal, TXT slate), file name, kind and status line, a five-segment stage bar (Read, Mask, Identify, Layout, Ready: green done, amber stopped for the person, red failed, grey not reached) and a status pill. A right column with "This batch" counts (Ready, Need you, Can't read) and "Masked before saving" counts by type with "Originals stay in your encrypted books folder. Nothing leaves this PC." Rows that need the person are tinted.
- **What is it screen.** Two columns: the paper preview on the left, on the right a panel "Suggested: Bank or card statement" with a "94% sure" pill and the evidence list with check icons, then the kind list as radio rows (name, "Goes to: …", a small confidence bar with its percent). Keys 1 to 5 pick a kind.
- **Match the layout screen.** Two columns. Left: the paper preview, a white sheet whatever the theme, with the masked header lines and the table, and each mapped column lit in its field's colour (header cell gets a coloured top rule, cells a light tint), plus a colour legend. Right: a banner ("New layout. TrueBalance guessed every column below from the headings. Check them, name it, done." in accent, or "Matches “<name>”. Read <n> times before with no fixes." in green), then one row per field (colour square, field name, "needed" tag when required, a one-line meaning, a column picker, and a sample value from row 2 such as "e.g. 86.17"). Hovering or focusing a field row lights that column more strongly on the preview. Then the kind's options (date style, amount layout), the template name box ("Saved on this PC only."), chips of saved templates for this kind, and a source line naming the IRS pages the needed fields come from.
- **Check and add screen.** A row of check cards (green or amber top edge, title, one sentence, status pill), a data grid with a total row (rows already in the books shown dimmed with an "Already in books" pill), and the primary button with the exact count, such as "Add 4 entries to the ledger".
- **Templates screen** (under Setup): the saved templates as a list with kind, format, times used and last used, with Rename and Delete (Delete asks inside the page, never with `confirm()`).
- **Tokens** (light, then dark). Background `#eef1f5` / `#0a0f17`; second background `#e3e8ef` / `#0f1622`; surface `#ffffff` / `#121a26`; second surface `#f6f8fb` / `#172131`; line `#dfe4ec` / `#223047`; strong line `#c9d1dd` / `#2e3f5a`; ink `#0f1b2b` / `#e7edf6`; second ink `#41506a` / `#b4c0d3`; muted `#6b7a90` / `#8392a9`; accent `#1d5cff` / `#6f97ff` with accent ink `#ffffff` / `#06122e` and accent soft `#e6edff` / `#18264a`; ok `#0b8a6a` / `#3fcf9f` (soft `#e1f4ee` / `#0f2b23`); warn `#b66a00` / `#f0b04a` (soft `#fdf0db` / `#2f2410`); bad `#c8372a` / `#ff7d6e` (soft `#fbe6e3` / `#331816`); masked token `#b4235a` / `#ff7fab` on `#fbe4ee` / `#33162a`. Field colours f1 to f7: `#1d5cff #0b8a6a #c77d00 #c8372a #0e7c9a #5b6b84 #8a5a00` / `#6f97ff #3fcf9f #f0b04a #ff7d6e #4fc6e6 #9aa9c2 #d9a54a`. Body background adds two soft radial washes (accent at top right, ok at bottom left, about 10 percent strength). Radius 12px for panels, 9px for buttons, 999px for pills. A two-layer soft shadow on the window only.
- **Fonts, bundled, never from the internet.** UI: Geist (400, 500, 600, 700). Numbers and file names: Geist Mono (400, 500) with tabular figures. Page headings only: Fraunces (500, 600). Install them from `@fontsource` packages (verify each package, its licence and version on npm and tag them), remove the three old font packages, and keep `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` empty. Don't use Inter, Roboto, Arial or Space Grotesk.
- **Motion.** Rows and panels rise 6px into place with a short stagger, and stage-bar segments fill left to right on first show. All motion sits behind `prefers-reduced-motion: no-preference`; at rest every screen is complete.
- **Theme.** Light and dark both, through tokens only, following the system setting, with `data-theme="light"` or `"dark"` on the root able to override it. Write the spec into a new `docs/design/app-theme.md` that replaces `docs/design/ledger-theme.md` (delete the old file and fix links to it).

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise `git checkout -b feat/m5-paper-inbox origin/main`.
2. Precondition, stop and report without changing anything if it fails: `OfflineCPA/src/Infrastructure/Reporting/ReportFileExporter.cs` on `origin/main` contains the formula-safe CSV prefix (PR 75), and `global.json` pins the .NET 8 SDK.
3. Tools: `node --version` 20 or later and `python3` present. Run `dotnet --list-sdks`; if no `8.0.x` line, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. If that fails, don't look for another way: CI is the backend gate, and you show test-first by pushing the new tests first, letting CI show them failing, then pushing the code (paste both CI result lines).
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

`wiki/index.md`, then `wiki/entities/uploads.md`, `wiki/entities/frontend-shell.md`, `wiki/entities/data-and-migrations.md`, `wiki/entities/windows-app.md`, `docs/adr/0011-local-modular-monolith.md`. Then only these, for shapes: `OfflineCPA/src/Application/Interfaces/IStatementImporter.cs`, `IImportStore.cs`, `IPiiMasker.cs`, `IDocumentVault.cs`, `OfflineCPA/src/Application/Imports/ImportUseCases.cs`, `OfflineCPA/src/Infrastructure/Services/*.cs`, `OfflineCPA/src/Domain/Entities/CsvMappingProfile.cs`, `OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs`, `ImportEndpoints.cs`, `PrivacyEndpoints.cs`, `OfflineCPA/frontend/src/shell/*`, `OfflineCPA/frontend/src/shared/*`, `OfflineCPA/frontend/src/features/intake/*`. Never read a file twice in this session unless it changed.

## You own

- New `OfflineCPA/src/Application/Papers/**` (model, ports, use cases) and `OfflineCPA/src/Domain/Entities/PaperTemplate.cs`.
- New `OfflineCPA/src/Infrastructure/Papers/**` (readers, statement kind, receipt stub, template store, module); the moved code from `Infrastructure/Services/CsvStatementImporter.cs`, `OfxStatementImporter.cs`, `PdfFileParser.cs` (delete them once moved; keep `StatementValues.cs` if still used); `Infrastructure.csproj`; the template entity configuration and one migration in each of `Infrastructure/Migrations` and `Infrastructure/Data/Sqlite/Migrations`.
- New `OfflineCPA/src/Backend/Endpoints/PaperEndpoints.cs` and `TemplateEndpoints.cs`; in `ImportEndpoints.cs` only the removal of the old profile route once templates replace it.
- `OfflineCPA/frontend/**`: the theme, the shell, the new `features/papers/` (inbox, what is it, layout, check) and `features/templates/`, the restyle of every existing feature, `package.json` and its lock file.
- `docs/design/app-theme.md` (new), `docs/design/ledger-theme.md` (deleted), new `wiki/entities/paper-inbox.md`, the sentences about your change in `uploads.md`, `frontend-shell.md` and `data-and-migrations.md`, hash lines, and tests for all of it.

## API (all behind the existing launch-token lock; masked text only)

- `POST /api/papers` (multipart, one or more files): stores each in the vault through the existing upload path, starts Read and Mask, returns ids.
- `GET /api/papers`: the inbox, one row per paper with file name, format, stage states, suggested kind, matched template name and status.
- `GET /api/papers/{id}/preview?rows=12`: the masked neutral model (header lines, headers, first rows) plus the kind suggestions with scores and evidence.
- `POST /api/papers/{id}/kind` with the kind id.
- `GET /api/templates?kind=statement`, `PUT /api/templates/{id}` (rename), `DELETE /api/templates/{id}`.
- `POST /api/papers/{id}/template`: either `{templateId}` or `{name, fieldMap, options}` to save a new one; returns the records preview.
- `GET /api/papers/{id}/review`: records, checks and the count that will be added.
- `POST /api/papers/{id}/add`: hands confirmed records to the kind's destination; returns where they went (for statements, the import batch id).
- Every route returns "Unlock the books first." while the books are locked, as the rest of the app does.

## Swarm slices (for helper subagents)

- Helper 1: the five readers and the OFX reader, each with its tests and fake fixture files (made in the test, never real papers), the zip and type checks, and the caps.
- Helper 2: `PaperTemplate`, the fingerprint, the template store, the two migrations with the profile migration, the map guesser, and their tests.
- Helper 3: the frontend theme, fonts, shell and the restyle of the existing screens, with their existing tests kept green.
- The main session agrees the interfaces in `pstack:sharpen` first, then builds the statement kind (detector, records, checks, destination), the endpoints, the four paper inbox screens and the Templates screen, integrates and runs every gate.

## Tests first: each failing once, then passing

- Each reader turns a small fake file into the expected neutral model; a renamed file whose first bytes don't match is refused; a scanned PDF stops at Read with the scan message; a `.docx` over the zip limits and a `.docm` are refused; an HTML file with `<script>`, `<img src>` and `<link>` loads nothing (a handler that fails the test on any request) and yields only its table and text.
- The masked preview and every API response hold no fake SSN, account number, name, street, phone or email from the fixture.
- The statement detector scores a fake statement at 80 or more and a fake trip log under 40; evidence strings hold no value from the paper.
- The fingerprint is the same for two statements with the same headers and different values, and different when a column is added.
- An existing CSV profile becomes a statement template with its name and map, on both stores.
- A saved template is matched on the next paper with the same layout, which skips the layout step.
- Balance check passes on a fake statement that adds up and warns on one that doesn't; a duplicate line is flagged, not dropped; Add creates one import batch with the right row count, visible in Sort and post.
- Frontend: the shell shows the left menu with every route, the badge count, and first-run redirects; the inbox renders stages from the API; the layout screen lights a column when its field row is hovered or focused; the check screen's button shows the exact count; the Templates screen renames and deletes with an in-page confirm. Existing screen tests still pass.

## Frontend rules

- A screen is one folder, `src/features/<name>/`, with a `route.tsx`. Change the `Route` type from `step` to `section` (`main` or `setup`), `icon` and an optional `badge` source; the shell builds the menu from routes. Call the backend only through `src/shared/api.ts`.
- Use the theme's tokens and classes only. Plain words on screen, labels on every field, keyboard reachable, errors next to the field that caused them. Show tax IDs and account numbers only masked or as their last four.
- Nothing secret or personal goes into the URL, `localStorage`, `sessionStorage`, logs or the console. Upload ids stay in memory, as `handoff.ts` does today.

## How to run this (Veeresh's rules)

- Run the whole slice in `/dyl-mode` (the dyl-stack plugin, layered on pstack): root causes over symptom patches, The Algorithm before design, terse verified delivery. Its `principle-the-algorithm` step (question the requirement, delete, then optimize, accelerate, automate) may question and cut how you build something, never a line under "Decisions already made", a gate or a safety rule; if you think one of those is wrong, say so in your report instead.
- Work in these steps, writing one checkpoint line at the end of each: step, turns used, files read, and the usage your tool shows (or "Data not available."). If the pstack or dyl-stack skills are not installed in this session, do each step inline and say so once.
  1. `pstack:sharpen`: restate the slice, the owned files, the helper split and the gates in ten lines or fewer, and agree the interfaces.
  2. `pstack:swarm`: start the helpers as subagents on the cheaper model tier, at most 3, each with a 14-turn cap. You may start them as `dyl-agent` subagents only if that agent runs on the cheaper tier; otherwise use plain subagents and give them the dyl-mode rules in one line. Give each helper only its file list, the agreed interfaces and the tests it must make pass.
  3. `pstack:ralph`: integrate and iterate until the gates pass, at most 3 rounds. Don't start a self-repeating loop beyond that.
  4. `pstack:correct`: fix what the gates found, then rerun only the narrow regression.
  5. `pstack:architect`: check the diff against SOLID, the layer rules, the import boundaries and "You own". Then run `/dyl-review` on your own diff (the normal review, not "deep", so nothing goes to an outside review service) and fix every comment it raises or say why not. Paste its green, yellow or red call in the PR body.
  5b. `/dyl-ready-pr`, only to fix merge conflicts and get CI green on the draft PR. Skip its mark-ready step and any deep review: the PR stays a draft until Veeresh's architect marks it ready, and it never merges.
  6. tdd throughout (failing test first), then unslop the PR body, docs and comments.
- No reviewer seat beyond the `/dyl-review` pass in step 5: Veeresh's architect reviews the draft PR.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. New routes go in an `IEndpointModule`; new adapters register through their own `IAdapterModule`. No network calls, CDNs, telemetry or AI SDKs in the app. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or an AI model in code, docs, commits or the PR.

## Budget gate (the turn cap is the one you can count)

- Caps: 260k counted tokens (uncached input plus output) and 85 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 200k, 65 turns.
- Start every reply with `Turn n of 85`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, dropping first: the Templates screen's rename, then the stage-bar animation, then the text reader's fixed-width guess (keep plain lines).
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (library version, licence, API behaviour, IRS rule) against a primary source before you write it. Copies of one origin count as one source.
- Tag each inline with a link and agreeing sources over sources checked, for example `[High 3/3]` or `[Moderate 1/1]`. If you can't verify it, write "Data not available." and do not guess.
- Already checked by Veeresh's architect, usable with these tags: irs.gov "What kind of records should I keep" lists supporting documents that identify the payee, the amount paid, proof of payment, the date incurred and a description, and names account statements among them [Moderate 1/1]; IRS Publication 583 says a statement used as proof of payment must show the amount, the payee's name and the transaction date [Moderate 1/1]. Link both in the source line on the layout screen.
- Label your own tests [Tested] and your design choices [Inferred]. Recordkeeping support only, not legal or tax advice.

## Wiki rules

- Do not edit `wiki/log.md` or `wiki/index.md`. Put the log line you would add in the PR body under "Wiki log line".
- On a shared page, change only the `checked:` hash lines and `#L` anchors for files you changed, plus the sentences about your change.
- Use `python3 .agent/scripts/wiki_lint.py --refresh` to rewrite stale hashes instead of editing them by hand.

## Gates (paste every output in the PR body or your report)

- Each new test failing once, then passing (local output, or the two CI result lines when the .NET SDK can't install).
- `dotnet test OfflineCPA/OfflineCPA.sln`: counts, with the total on `main` before your first commit (483 on CI after PR 75), or CI's count.
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`: counts. `npm audit --omit=dev`: 0. `npm audit`: no critical or high.
- `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` prints nothing.
- The Windows CI job is green and `--self-test` passes.
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI is green on the draft PR.
- Screenshots: add light and dark screenshots of the four paper inbox screens to the PR body if your session can run the frontend headless; otherwise say "Data not available."

## Git and the PR

- Conventional Commits, for example `feat(papers): readers turn PDF, Word, web, text and CSV into one model`, `feat(papers): saved templates replace CSV profiles`, `feat(papers): statement kind with balance and duplicate checks`, `feat(ui): modern app window with a left menu`, `docs: app theme spec`.
- No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body. This overrides any default attribution or footer your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M5, paper inbox and modern app window` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`), since `gh pr create` is refused in cloud sessions. If that fails too, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per layer, the gate outputs, any difference from the design spec with its reason, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd, terse as dyl-mode asks)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per layer (readers, kinds, templates, statement, screens), tests with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
