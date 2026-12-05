# TrueBalance prompt 06: PII sanitization layer, encrypted vault and no-leak tests

Phase: P1 | Branch: `feat/pii-layer` | Token cap: 120k | Estimate: 85k | Max helper seats: 3 (the reviewer counts as one)
Depends on: 04b, 05 and 05c merged (all on `main` at `7cb49cf`, 2026-11-27). Runs at the same time as 07 (tax maps); see "Running beside 07".

You are working in the TrueBalance repo. This prompt is self-contained. Do this one PR only. Backend only: add no UI (prompt 10 builds the unlock screen).

## Why

Users will import bank statements, W-2s and W-9s. Today uploads are stored as plain files, and three masking gaps from the PR 45 review are still open. Until this PR merges, nobody should load real documents.

## State of main (2026-11-27, `7cb49cf`)

- Masking core (04b): `PiiPolicy`, `IPiiMasker`, four detectors in `OfflineCPA/src/Infrastructure/Pii/Detectors/` (SSN, EIN/ITIN, bank account, ABA routing), tokens `[TYPE ****last4 fp:<hex>]`, masked logs and error bodies. `PiiType` says 06 adds cards, dates of birth and addresses.
- Import (05, 05b, 05c): staged rows hold masked text only. Importers read a file path: `IDocumentVault.FindPath` is called in `ImportUseCases.cs` (`ImportStatement` and `PreviewCsvLayout`) and passed to `IStatementImporter.ParseAsync(path, map)`.
- Upload store: `SecureUploadStore` (`IDocumentVault`) writes a generated file name, unencrypted. The folder watcher stores each file in the vault and queues a batch.
- 182 to 183 tests pass (one key-store test skips on Windows).

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/index.md`, `wiki/entities/pii-masking.md`, `wiki/concepts/pii-boundary.md`, `wiki/entities/uploads.md`, `wiki/entities/statement-import.md`, `docs/adr/0005-pii-minimize-mask-encrypt-ai-boundary.md`.

## Change

1. **Detectors.** Extend `PiiPolicy`, `PiiType` and the shared fixtures; do not fork them. Add card numbers (Luhn check), dates of birth and street addresses. Local patterns only, no AI or remote service.
2. **Close the three gaps carried from the PR 45 review** [Tested on PR 45 at 3154cb5]. Each gets a failing test first:
   - an unbroken run of 18 or more digits is left raw;
   - an account number joined to an SSN by an underscore is left raw (shape: SSN, `_`, then account digit groups joined by `_`);
   - digit runs split by a double space, `--` or ` - ` are left raw.
   Also add a false-positive test that a list of invoice numbers ("Invoices 1001 1002 1003 1004 1005") is not masked, plus phone numbers and plain dates.
3. **Masking reach.** Detection already runs at import. Add it to free-text fields (journal memos and any description an API accepts) and to document text before it is stored or logged. Extend the log redaction filter to the new types.
4. **Encrypted vault.** `EncryptedFileVault` implements `IDocumentVault` and replaces `SecureUploadStore` for new uploads.
   - AES-GCM from .NET built-ins. The key is derived from a passphrase. Arena PBKDF2 (built in) against Argon2id (needs a vetted, pinned, offline package), cite sources, and pick one.
   - Vault settings (salt, KDF parameters, a key check value) live in a file next to the vault, not in the database.
   - Unlock: `POST /api/vault/unlock` takes the passphrase and keeps the derived key in memory only, never on disk or in logs. While locked, upload and import refuse with the fixed message "Unlock the books first." A wrong passphrase fails closed.
   - Replace `FindPath` with a method that opens a decrypted read stream, and change `IStatementImporter.ParseAsync` to take a stream, so no decrypted copy is written to disk. Update the import use cases and importers to match.
   - Existing plain files: add a one-time "encrypt existing uploads" step that encrypts each file then deletes the plain copy. Test it.
5. **Field-level encryption primitive.** Add `IFieldProtector` (protect, unprotect, show masked such as `***-**-1234`) with tests on a test-only type. Add no column that uses it yet: 08 adds the vendor TIN for 1099s.
6. **Exports** default to masked values. Full values only when the caller opts in per export, and that choice is logged without the values.
7. **Temp files and purge.** Delete any staging copy after import. Add a "purge originals" use case that refuses unless the caller confirms, and whose response warns about IRS record retention periods (cite the IRS "How long should I keep records" page with a confidence tag).
8. **`docs/privacy.md`**: no AI model ever receives raw PII. Any future `IAiAssist` gets tokenized text only, ships disabled, and each use shows in the network log. Cite NIST SP 800-122 for minimization with a confidence tag. Not legal or tax advice.

## Tests first (tdd): each failing once, then passing

Fake values only, from the shared fixtures:
- one detection test per new type, with false-positive checks;
- one test per carried gap (item 2);
- fake SSNs, account and routing numbers, and card numbers run through upload, import, post, export and an error path: none appear raw in logs, exports, API error bodies, database rows, or the vault files on disk;
- vault round trip; a wrong passphrase fails closed; a locked vault refuses upload and import;
- the existing no-leak tests and `ImportNoLeakTests` still pass.

## If the cap gets close

After sharpen and how, if your estimate is over the cap, do items 1 to 3 and 8 in this PR and stop. Report the rest as "06b: vault" so Veeresh can launch it next. Do not start the vault half way.

## Running beside 07 (ownership fences)

07 runs at the same time on `feat/tax-maps`. To keep the two PRs apart:
- **07 owns** `Account.cs`, `TaxLineItem.cs`, the seed charts in `OfflineCPA/src/Infrastructure/Seed/`, the chart seeder, `tax-maps/`, `wiki/index.md`, `wiki/entities/charts-of-accounts.md`, `wiki/entities/data-and-migrations.md`, and the only EF migration in the pair. Do not edit them.
- **06 adds no migration and no new column.** If you find you need one, stop and ask Veeresh first.
- **06 owns** `OfflineCPA/src/Infrastructure/Pii/`, `Domain/Pii/`, the vault and upload code, the import use cases and importers, `docs/privacy.md`, `wiki/entities/pii-masking.md`, `wiki/entities/uploads.md`, `wiki/entities/statement-import.md` and `wiki/concepts/pii-boundary.md`. Link any new wiki page from `pii-boundary.md`, not from `wiki/index.md`, so the wiki lint orphan check still passes.
- **Shared file:** `OfflineCPA/src/Backend/Program.cs`. Add your wiring as one contiguous block, or better, inside `PiiModule`. Touch no other line.
- If 07 merges first and GitHub shows a conflict, make `feat/pii-layer-2` from the latest `main`, cherry-pick your commits, fix the conflict there, open a new draft PR that says it replaces the old one, and close the old one. No rebase, no force push, no `git merge`.

## Background (from the 2026-11-19 review; many items are fixed on main now)

Repo: github.com/veeresh-bikkaneti/TrueBalance (public). App code lives in `OfflineCPA/`: .NET 8 solution (`src/Domain`, `src/Application`, `src/Infrastructure`, `src/Backend` minimal API), Vite + React frontend (`frontend/`), docker-compose with Postgres 15. TrueBalance is a free, open-source, offline bookkeeping app for small businesses and households. It must balance books and produce reports a CPA can use to file taxes. It must never connect to the internet unless the user turns on an integration, and no AI model (local or remote) may ever receive raw PII.

Review findings this work fixes (verified by running the code on 2026-11-19, commit 406eec1):
- No EF migrations, so `/api/transactions` and `/api/export` return 500 on a fresh database.
- `/api/upload` saves using the raw client filename, so a crafted filename writes files outside the upload folder (path traversal, confirmed).
- Uploads are stored unencrypted; no auth; Postgres, API and UI ports are published on all interfaces; DB password is hardcoded in docker-compose.yml and Program.cs; compose runs in Development mode and leaks stack traces.
- PDF text is extracted and thrown away; CSV is ignored. No journal entries are ever created; the Excel export has only date, description and file path.
- `TaxLineItem` enum targets Form 1120-S only, and labels Travel/Meals as lines 20/21 (current 1120-S instructions: line 19 is Energy Efficient Commercial Buildings Deduction, line 20 is Other Deductions).
- Frontend hardcodes `http://localhost:5030/api`; backend listens on 5159 (launchSettings) or 8080 (Docker).
- Zero backend tests; 3 eslint errors; npm audit flags axios (high), form-data (high), follow-redirects (moderate).
- Docs (`walkthrough.md`, `architecture_research.md`) claim features that do not exist.

Target architecture (all prompts build toward it):
- Domain (no I/O): Account, JournalEntry with Posting lines (sum must be 0), Period, Reversal; tax maps as versioned data; PII policy (classify, mask, tokenize).
- Application: use cases (ImportStatement, CategorizeTransaction, PostEntry, Reconcile, BuildReport) depending only on interfaces.
- Ports in Application, adapters in Infrastructure: ILedgerStore, IStatementImporter, IDocumentVault, IReportExporter, INetworkGate (default deny, every outbound call must pass it and is logged), IAiAssist (no implementation by default; tokenized input only).
- UI: React shell -> feature components (Setup wizard, Transactions, Reconcile, Reports, Settings/Network log). Approved mockup: `docs/mockups/setup-wizard.html` (if you can't open it, the flow is: who the books are for -> lock books with passphrase -> import statement with PII masked -> review and post balanced entries -> CPA reports).
- Reports and exports are read-only views over posted ledger entries. Never generate a report from raw imported files.

## Budget (token economy)

- `AGENTS.md` section 3 holds the rules; this header's cap wins. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- Count every helper's tokens against the cap. The reviewer reads only the diff and this prompt's Change list, gets at most 15k of the cap, and reports one accept or reject line per item. If its share runs out, stop and report instead of re-running it.
- Never name a vendor or model.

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

## Git and PR rules

- Start from the latest `main` (after the previous prompt's PR is merged). Branch name is in the header.
- Conventional Commits. No `Co-Authored-By` or any AI trailer. No "Generated with" line in the PR body.
- No rebase, no force push, no `git merge`. Use cherry-pick or `--ff-only` if you need to sync.
- Open a draft PR only. Veeresh reviews and merges; never merge.
- PR body: a "Before:" paragraph, an "After:" paragraph, one sentence on what the change does, then a short "How" paragraph, then the test commands run with pass counts.

## Gates (paste every output)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: paste the counts (183 total on `main`).
- `python3 .agent/scripts/wiki_lint.py`, run from the repo root, passes with no STALE entries after you update the wiki pages you own.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on the draft PR.

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per Change item, tests run with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
