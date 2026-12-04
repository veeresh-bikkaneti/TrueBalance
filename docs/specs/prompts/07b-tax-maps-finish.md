# TrueBalance prompt 07b: finish the tax maps: verified lines, enum removed, charts mapped

Phase: P1 | Branch: push to `feat/tax-maps` (PR 50) | Token cap: 300k counted | Estimate: 200k | Helper seats: 1 (a mid-tier reviewer; the main session builds)
Depends on: PR 50 open at `37040e7` (07 part 1). Start now. Run it alone, first; the fences below still hold while other PRs are open.

You are working in the TrueBalance repo. This prompt is self-contained. Push to PR 50 only, so one PR delivers all of 07. Backend and CI only: add no UI.

## Why

PR 50 added the map files, `TaxMapValidator` and 7 tests, and changed nothing that runs. The enum still drives every account. 9 of 22 Form 1120-S lines (including 1a and 2) and 2 of 16 Schedule C lines say "Data not available.". The Schedule C map also skips some Part II lines.

## State (2026-11-27)

- `main` is at `0957aab` (PR 51 merged). PR 50 is based on `7cb49cf`; if GitHub says it is behind, ask Veeresh to press "Update branch" rather than merging locally. PR 50 adds `tax-maps/schedule-c-2026.json`, `tax-maps/1120s-2026.json`, `tax-maps/household.json` and `OfflineCPA/src/Infrastructure/TaxMaps/TaxMapValidator.cs`, plus `TaxMapTests`. Line IDs look like `SCHC-8` and `1120S-1A`. Accounts map by four-digit code.
- `Domain/Enums/TaxLineItem.cs` is still stored as the `int` column `Account.TaxFormLine`, and it still labels `OtherDeductions = 19`, `Travel = 20`, `Meals = 21`. `JsonChartOfAccountsSeeder` parses seed names with `Enum.TryParse`.
- `.github/workflows/ci.yml` runs backend, frontend and wiki jobs.

## Before you start

- This prompt sits in `.scratch/tb-prompts/` inside the repo. Make sure `.scratch/` is listed in `.git/info/exclude` (add it if not), so nothing there is ever committed.
- If they exist, remove the leftover swarm worktrees with `git worktree remove ../tb-06b`, `../tb-06c` and `../tb-07b`, then `git worktree prune`. Delete the local branches `feat/pii-vault` and `feat/pii-detector-gaps` only if `git log origin/main..<branch>` shows no commits.
- Keep `memory/swarm-s1-06b-06c-07b-resume.md` and anything else the swarm run left out of every commit. Check `git status` before each commit.

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/index.md`, `wiki/entities/charts-of-accounts.md`, `wiki/entities/data-and-migrations.md`, then the PR 50 files above.

## Change

1. **Verify every line.** Check each line in both forms against the current IRS form and its instructions, and replace every "Data not available." you can verify. Add the missing Schedule C Part II lines, so 8 to 27b are all present. Keep the fix in place: 1120-S line 19 is the Energy Efficient Commercial Buildings Deduction, and line 20 is Other Deductions, which holds travel and meals.
2. **Remove the enum.**
   - `Account` gets a nullable string `TaxLineId`.
   - The seed charts carry line IDs instead of enum names.
   - The seeder checks each ID against the chart's map and fails loudly on an unknown one.
   - Delete `TaxLineItem.cs` and every use of it.
3. **Know which map applies.** If the books don't already record which chart they were set up with, store the chart and the tax year in one small book-settings record. The active map is then found by chart and year, so changing the year swaps maps with no code change.
4. **Every seeded account maps to a valid line.** That includes the sole-proprietor chart, which today has none.
   - Add a "Sales returns and allowances" account to the sole-proprietor chart (Schedule C line 2) and to the S-corporation chart (1120-S line 1b). A customer refund posts there.
   - Balance-sheet accounts may map to the `NONE` line.
5. **`IsMeals` flag** on accounts, with a note for the CPA on the 50% limit (cite IRS Publication 463).
6. **Mileage log** entity with date, purpose, miles, and start and end odometer, plus its store. Add no route or UI yet.
7. **1099 threshold per tax year as data**, for example in the map's year file. For 2026 payments, sources report $2,000, adjusted for inflation after 2026: verify and tag it. Add no vendor entity: 08 does that.
8. **CI schema step:** a step in `ci.yml` runs the map validation on its own, so a broken map file fails CI even when no test touches it.
9. **One migration, added last** after all tests pass. It adds `TaxLineId`, `IsMeals`, the mileage log table and the book-settings record. It maps each old enum value to the matching 1120-S ID; `None` becomes null. Then it drops `TaxFormLine`. Write a `Down` that restores the column.
10. **Wiki:**
    - Add a `wiki/entities/tax-maps.md` page and link it from `wiki/index.md`.
    - Update `charts-of-accounts.md` and `data-and-migrations.md`.

## Tests first (tdd): each failing once, then passing

- every seeded account in each chart maps to a valid line in its map;
- changing the tax year swaps maps with no code change;
- the migration maps every old enum value present in the seeds to an ID, and `None` to null;
- the seeder refuses an unknown line ID;
- the schema check fails on a broken map file, both in a test and in the CI step;
- the 2026 1099 threshold reads from data, not code.

## Running beside 06b and 06c (ownership fences)

06b (`feat/pii-vault`) and 06c (`feat/pii-detector-gaps`) may run at the same time.
- **07b owns:** `Account.cs`, `TaxLineItem.cs`, the seed charts in `OfflineCPA/src/Infrastructure/Seed/`, the chart seeder, `tax-maps/`, `OfflineCPA/src/Infrastructure/TaxMaps/`, `OfflineCPADbContext` and its configurations for these types, `.github/workflows/ci.yml`, `wiki/index.md`, `wiki/entities/charts-of-accounts.md`, `wiki/entities/data-and-migrations.md`, and the new tax-maps page. **07b has the only EF migration.**
- **06b and 06c own:** upload, vault and import code, everything under `Infrastructure/Pii/`, `Infrastructure/Vault/` and `Domain/Pii/`, the PII tests and fixtures, `docs/privacy.md`, `docs/privacy/`, and the uploads, import and PII wiki pages. Do not edit them.
- **Shared file:** `OfflineCPA/src/Backend/Program.cs`. Add your wiring as one contiguous block, or better, in a module class of your own.
- If 06b or 06c merges first and GitHub shows a conflict, make `feat/tax-maps-2` from the latest `main`, cherry-pick every commit except the migration, and regenerate the migration. Open a new draft PR that says it replaces PR 50, then close PR 50. No rebase, no force push, no `git merge`.

## Budget

- Counted tokens are uncached input plus output, for the main session and every helper together. Cached input is reported but not counted.
- Build in the main session. Start no builder helper: on 2026-11-27 each helper used 43k to 75k counted tokens re-reading the repo before it wrote anything. This overrides the main-session scope line in `AGENTS.md` section 3 for this PR only.
- Keep every file you create inside the repo. Do not read or write outside it, and never create a worktree outside it.
- `AGENTS.md` section 3 holds the rules; this header's cap wins. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- The reviewer reads only the diff and this Change list, gets at most 12k, reports one accept or reject line per item, and runs once.
- If the cap gets close, finish items 1, 2, 4 and 9 first (the enum removal), push, and report the rest as left.
- Never name a vendor or model.

## Facts (Veeresh's source rules)

- Verify every external fact (IRS line, threshold, standard, library behavior, version) against a primary source before you write it. Copies of one origin count as one source.
- Tag each one inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Not legal or tax advice: frame IRS items as recordkeeping for a CPA.

## How to run this

- The main session plans, builds, integrates and verifies. The only helper is the reviewer named in the header. Never name a specific model in code, docs or commits.
- pstack steps, in order (inline if pstack isn't installed): sharpen, statechart, swarm (split the work into slices, then do them one after another in the main session), architect, arena (two options for the riskiest choice, pick one with one reason), how, tdd (failing test first; run only the narrow regression the gates need), unslop (PR body, docs, comments).
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. No network calls, CDNs, telemetry or AI SDKs. Fake data only in tests and fixtures. Docs describe only what the code does.

## Gates (paste every output)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: paste the counts (190 total on PR 50 at `37040e7`).
- `python3 .agent/scripts/wiki_lint.py`, run from the repo root, passes with no STALE entries after you update the wiki pages you own.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on PR 50, including the new schema step.

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per Change item, tests run with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.

## Git

- Conventional Commits, for example `feat(tax): map accounts to versioned tax lines and drop the enum`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Push new commits to `feat/tax-maps` only and keep PR 50 a draft. Never merge. Update the PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", then the test counts.
