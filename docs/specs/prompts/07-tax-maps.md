# TrueBalance prompt 07: Tax category maps as versioned data, beyond S-corp

Phase: P1 | Branch: `feat/tax-maps` | Token cap: 120k | Estimate: 80k | Max helper seats: 2 (the reviewer counts as one)
Depends on: 03 merged (on `main`; latest is `7cb49cf`, 2026-11-27). Runs at the same time as 06 (PII layer); see "Running beside 06".

You are working in the TrueBalance repo. This prompt is self-contained. Do this one PR only. Backend only: add no UI.

## Why

Tax lines are a C# enum, `TaxLineItem`, written for Form 1120-S only, and two of its lines are wrong. A household or a sole proprietor gets no tax lines at all, and a new tax year needs a code change.

## State of main (2026-11-27, `7cb49cf`)

- `Domain/Enums/TaxLineItem.cs`: 1120-S lines 1a to 19 plus Schedule L lines, stored as an `int` column `Account.TaxFormLine`. It labels `OtherDeductions = 19`, `Travel = 20`, `Meals = 21`.
- Seed charts in `OfflineCPA/src/Infrastructure/Seed/`: `s-corporation.json` (20 accounts with enum names), `sole-proprietor.json` (17 accounts, all `None`), `household.json` (15 accounts, all `None`, including a "Credit Card" liability). `JsonChartOfAccountsSeeder` parses the names with `Enum.TryParse`.
- There is no vendor entity yet.
- 182 to 183 tests pass (one key-store test skips on Windows).

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/index.md`, `wiki/entities/charts-of-accounts.md`, `wiki/entities/data-and-migrations.md`, `wiki/entities/ledger.md`.

## Change

1. **Versioned map files**: `tax-maps/schedule-c-2026.json`, `tax-maps/1120s-2026.json` and `tax-maps/household.json` (categories only). Each account maps to a form line ID, and each map file carries source links and a confidence tag. Validate the files with a JSON schema that CI runs.
2. **Verify every line** against the current IRS form or instructions before writing it. Fix the 1120-S mapping: line 19 is the Energy Efficient Commercial Buildings Deduction and line 20 is Other Deductions, so travel and meals go under Other Deductions. Schedule C Part II covers lines 8 to 27b.
3. **Give every seeded account a valid line**, including the sole-proprietor chart (Schedule C). Add a "Sales returns and allowances" account to the sole-proprietor chart (Schedule C line 2) and to the S-corporation chart (1120-S line 1b). 05b left this account to you: a customer refund posts there.
4. **Account flag `IsMeals`** with a 50% limit note for the CPA (cite IRS Publication 463), and a **mileage log** entity (date, purpose, miles, start and end odometer) for vehicle use.
5. **1099 threshold as data per tax year**, not a constant in code. For 2026 payments sources report $2,000, inflation-adjusted after 2026; verify and tag it. Do not add a vendor entity or a 1099 vendor flag: 08 adds vendors with their TIN.
6. **One migration**, added last after all tests pass: map existing enum values to the new map IDs, then remove the enum.

## Tests first (tdd): each failing once, then passing

- every seeded account in each chart maps to a valid line in its map;
- changing the tax year swaps maps with no code change;
- the migration maps every old enum value present in the seeds to a map ID;
- the schema check fails on a broken map file.

Out of scope: report rendering and the CPA packet (08), vendors and 1099s (08).

## Running beside 06 (ownership fences)

06 runs at the same time on `feat/pii-layer`. To keep the two PRs apart:
- **07 owns** `Account.cs`, `TaxLineItem.cs`, the seed charts, the chart seeder, `tax-maps/`, the CI schema step, `wiki/index.md`, `wiki/entities/charts-of-accounts.md`, `wiki/entities/data-and-migrations.md` and any new tax-maps wiki page. **07 has the only EF migration in the pair.**
- **06 owns** everything under `Pii/`, the vault and upload code, the import use cases and importers, `docs/privacy.md` and the PII and import wiki pages. Do not edit them.
- **Shared file:** `OfflineCPA/src/Backend/Program.cs`. Add your wiring as one contiguous block, or better, in a module class of your own. Touch no other line.
- If 06 merges first and GitHub shows a conflict, make `feat/tax-maps-2` from the latest `main`, cherry-pick every commit except the migration, regenerate the migration, open a new draft PR that says it replaces the old one, and close the old one. No rebase, no force push, no `git merge`.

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
