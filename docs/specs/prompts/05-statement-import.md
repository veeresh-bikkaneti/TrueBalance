# TrueBalance prompt 05: Staged statement import: parse, preview, review, post

Phase: P0 | Branch: `feat/statement-import` | Token cap: 120k | Estimate: 80k | Max helper seats: 2 (the reviewer counts as one)
Depends on: Prompts 03, 04 and 04b merged (all on `main` at `0c8d3e2`, 2026-11-27). Runs in parallel with 07 (tax maps); see "Running beside 07".

You are working in the TrueBalance repo. This prompt is self-contained. Do this one PR only.

## Task

Replace "save a file, add a row" with a real import flow.

Scope:
1. `CsvStatementImporter` and `OfxStatementImporter` implementing `IStatementImporter`. CSV supports a column-mapping profile (date, description, amount or debit/credit, balance) saved per bank.
2. Imported rows go to a staging table (not the ledger), each linked to an import batch and the source document ID.
3. Duplicate detection (same account, date, amount, normalized description) flags rows instead of importing twice.
4. Use case `PostStagedRow`: user picks a category account; creates a balanced entry (bank account vs category). Rule-based suggestions (payee -> last used category) are local only.
5. PDF statements: keep text extraction behind `IStatementImporter` but mark PDF as "experimental"; never post PDF-derived rows without review.
6. Remove the auto-post behavior from the folder-watch service; the watcher only queues files for import.
7. Call `IPiiMasker` (from 04b) on every parsed field before any staging row, log line or error is written. Match duplicates on last-4 plus fingerprint, never on a raw number.

Acceptance criteria:
- Test: a sample CSV (fake data) produces staged rows with correct signs and decimals; nothing reaches the ledger until posted.
- Test: importing the same file twice flags duplicates.
- Test: posting a staged row creates exactly one balanced entry.
- The 04b no-leak test still passes with the real importers wired in.

Out of scope: new detectors, encryption and the vault (06); UI polish (10).

## Context (read first)

Repo: github.com/veeresh-bikkaneti/TrueBalance (public). App code lives in `OfflineCPA/`: .NET 8 solution (`src/Domain`, `src/Application`, `src/Infrastructure`, `src/Backend` minimal API), Vite + React frontend (`frontend/`), docker-compose with Postgres 15. TrueBalance is a free, open-source, offline bookkeeping app for small businesses and households. It must balance books and produce reports a CPA can use to file taxes. It must never connect to the internet unless the user turns on an integration, and no AI model (local or remote) may ever receive raw PII.

Read first, and nothing else until you need it: `AGENTS.md`, `wiki/index.md`, and `wiki/entities/ledger.md`, `pii-masking.md`, `uploads.md` and `data-and-migrations.md`. The wiki exists so you don't re-read the whole codebase; open a source file only when a wiki page points you to it or the page is marked STALE.

State of `main` at `0c8d3e2` [Tested by the architect, 2026-11-27]:
- Ledger core (03) is in: `EfLedgerStore`, balanced `JournalEntry` posting, periods. Reuse its post use case; don't write a second one.
- Ports and the network gate (04) are in. Add no outbound call.
- PII masking (04b) is in: `IPiiMasker.Mask` and `MaskDetailed` (returns last-4 and a fingerprint per match), fake values in `tests/TrueBalance.Tests/Pii/Fixtures/FakePii.cs`, and the no-leak tests in `tests/TrueBalance.Tests/Pii/PiiNoLeakTests.cs`. Known masking gaps are in `docs/privacy/masking-coverage.md`; don't fix them here (06 does).
- `IStatementImporter` (`src/Application/Interfaces/IStatementImporter.cs`) only returns extracted text, and `PdfFileParser` is its one adapter. Structured rows need a new port or a widened one; pick in the arena step.
- `src/Backend/Services/LocalFileProcessorService.cs` still adds a `Transaction` row for every file it sees (scope item 6 removes that). `FolderWatchLogTests` covers its logging.
- Upload route: `src/Backend/Endpoints/UploadEndpoints.cs`. Migrations: `src/Infrastructure/Migrations/` (`InitialCreate`, `LedgerCore`).
- Tests use `InMemoryLedgerStore` and the EF in-memory provider; follow that pattern.

## Running beside 07

07 (tax maps) runs at the same time and also adds an EF migration, so both PRs touch `OfflineCPADbContextModelSnapshot.cs`.
- Put every schema change in new entity and configuration files; don't edit 07's areas (tax maps, `TaxLineItem`).
- Add the migration as the last commit, on its own, after all tests pass on the in-memory provider.
- If 07 merges first and GitHub shows a conflict: make `feat/statement-import-2` from the latest `main`, cherry-pick every commit except the migration, regenerate the migration there, push, open a new draft PR that says it replaces the old one, and close the old one. No rebase, no force push, no `git merge`.

Target architecture (all prompts build toward it):
- Domain (no I/O): Account, JournalEntry with Posting lines (sum must be 0), Period, Reversal; tax maps as versioned data; PII policy (classify, mask, tokenize).
- Application: use cases (ImportStatement, CategorizeTransaction, PostEntry, Reconcile, BuildReport) depending only on interfaces.
- Ports in Application, adapters in Infrastructure: ILedgerStore, IStatementImporter, IDocumentVault, IReportExporter, INetworkGate (default deny, every outbound call must pass it and is logged), IAiAssist (no implementation by default; tokenized input only).
- UI: React shell -> feature components (Setup wizard, Transactions, Reconcile, Reports, Settings/Network log). Approved mockup: `docs/mockups/setup-wizard.html` (if you can't open it, the flow is: who the books are for -> lock books with passphrase -> import statement with PII masked -> review and post balanced entries -> CPA reports).
- Reports and exports are read-only views over posted ledger entries. Never generate a report from raw imported files.

## Budget (token economy)

- `AGENTS.md` section 3 holds the budget rules; the header cap wins over its tiers.
- Say the cap and your estimate before the first edit. Warn at 80%. Stop and ask Veeresh before you pass the cap.
- The reviewer reads only the diff and the acceptance criteria, gets at most 15k of the cap, and reports one accept or reject line per criterion. It counts toward the cap. If its share runs out, stop and report instead of re-running it.
- End the report with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`. Write "Data not available." for any number you can't measure.

## How to run this (orchestration)

- The main session only plans, integrates and verifies. Building, writing and review go to helpers on cheaper models, or to a Council Panel: one shared evidence pack, parallel clean-context seats, scoped re-votes on disagreements only. A mid-tier reviewer model accepts or rejects the work. Never name a specific model in code, docs or commits.
- Every helper seat has real overhead, so use the fewest seats that cover the work (the header gives a maximum). Small edits stay in the main session.
- Use the Edit tool for file changes (not shell rewrites).
- pstack steps, in order (if pstack isn't installed, do each step inline): sharpen (restate the goal and acceptance criteria in 3 lines), statechart (states and transitions of any flow you touch), swarm (split into parallel sub-tasks with owners), architect (where each piece sits in the layers), arena (two options for the riskiest choice; pick one with one reason), how (step plan), tdd (write the failing test first; run only the narrow regression needed to clear the gates, not the full suite unless the gate needs it), unslop (all prose: PR body, docs, comments).

## Engineering rules

- SOLID and clean code; loose coupling; reuse before adding; shell -> component layering in the UI.
- Domain has no I/O and no framework references. Application depends on interfaces only. Infrastructure implements them.
- A working mockup before any UI code. If the change has UI, put the mockup in `docs/mockups/` first and link it in the PR.
- Money is `decimal`, never float. Round only at posting and display.
- Offline rule: add no network calls, CDNs, web fonts, telemetry or update checks. No AI SDKs.
- PII rule: never put real or realistic personal data in code, fixtures, logs or screenshots. Use obviously fake values generated by a test helper.
- Keep docs honest: describe only what the code does.

## Facts (owner's source and evidence rules)

Any external fact (IRS rule, standard, library behavior, version number) in code comments, docs or the PR body follows these rules. Not legal or tax advice: frame IRS items as recordkeeping for a CPA.

#### 1. Grounding & Verification
- **Search First:** Actively use web search to ground responses in current information. Prioritize official documentation, primary datasets, source code, or user-provided files before secondary sources.
- **Deduplicate Sources:** Multiple articles or copies republishing the same underlying origin count as a single source.
- **Fact-Check Everything:** Independently verify every claim, number, version number, setting name, and reference.

#### 2. Zero Fabrication
- Base all analysis strictly on verified, provided, or cited real-world data.
- Never invent, estimate, or extrapolate missing figures.
- If required data cannot be verified or found, explicitly state: **"Data not available."** Drop unverified claims rather than guessing.

#### 3. Confidence Scoring & Phrasing
Evaluate each verified claim using the following scale and match your phrasing to the confidence level:
- **High (3+ agreeing primary sources):** Use definitive phrasing (e.g., *"confirms," "establishes"*).
- **Moderate (2 agreeing sources, or 1 primary source):** Use measured phrasing (e.g., *"indicates," "suggests"*).
- **Low (1 secondary source such as a blog/forum, or conflicting sources):** Explicitly flag the uncertainty (e.g., *"sources conflict," "preliminary reports suggest"*).
- **None (0 verifiable sources):** Omit the claim entirely.

#### 4. Source Attribution & Formatting
- **Inline Citations:** End every sourced claim or data point with a direct source link and a confidence tag showing agreeing sources over total sources checked—for example: `[High 3/3]` or `[Low 1/2]`.
- **Label Original Work:** Clearly separate verified facts from your own work by explicitly labeling analytical interpretations as **[Inferred]** and direct executions/checks as **[Tested]**.

#### 5. Statistical Rigor
When presenting quantitative data or analysis:
- Show all calculations step-by-step.
- Name the exact statistical method used (e.g., mean, median, standard deviation, linear regression).
- State the sample size ($n$) and exact timeframe for every metric.
- Cite the specific dataset or source for every input number.

Applied to this PR: tag format is `[High 3/3]` (agreeing sources / sources checked). Test results you ran are [Tested]; design choices and arena picks are [Inferred].

## Gates (paste every output)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: paste the counts (was 141 on `main`).
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries, after you add or update the wiki pages for import.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on the draft PR.

## Git and PR rules

- Start from the latest `main` (after the previous prompt's PR is merged). Branch name is in the header.
- Conventional Commits. No `Co-Authored-By` or any AI trailer. No "Generated with" line in the PR body.
- No rebase, no force push, no `git merge`. Use cherry-pick or `--ff-only` if you need to sync.
- Open a draft PR only. Veeresh reviews and merges; never merge.
- PR body: a "Before:" paragraph, an "After:" paragraph, one sentence on what the change does, then a short "How" paragraph, then the test commands run with pass counts.

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or blocked, with why). Then 3 to 5 bullets: what changed, tests with exact counts, the arena pick for the importer port with its one reason, and the one decision you need from Veeresh (if any). Explain any new concept in one plain sentence. End with the budget footer. Never name a vendor or model.
