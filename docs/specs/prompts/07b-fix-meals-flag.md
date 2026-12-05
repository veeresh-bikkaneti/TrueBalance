# TrueBalance prompt 07b-fix: carry the meals flag through the migration

Phase: P1 fix | Branch: push to `feat/tax-maps` (PR 50) | Token cap: 40k counted | Estimate: 25k | Helper seats: 0 (the main session does it; the architect already reviewed PR 50)
Depends on: PR 50 open at `647e329`. Start now.

You are working in the TrueBalance repo. This prompt is self-contained. Push to PR 50 only. Change the migration that PR 50 adds; it is not merged yet, so edit it in place and add no second migration.

## Why

The architect ran the `TaxLineIds` migration up and down on Postgres 16 with every old enum value [Tested]. Line IDs map correctly, and `Down` restores the column. One gap: an account stored with the old `Meals` value (21) becomes `1120S-20`, but `IsMeals` stays false, so the 50% flag is lost for existing books.

## Before you start

- This prompt sits in `.scratch/tb-prompts/` inside the repo, and `.scratch/` is in `.git/info/exclude`. Keep every file inside the repo.

## Read first, and nothing else until you need it

`OfflineCPA/src/Infrastructure/Migrations/20261127185050_TaxLineIds.cs` and `OfflineCPA/tests/TrueBalance.Tests/TaxLineTests.cs`.

## Change

1. In `Up`, before `TaxFormLine` is dropped, set `IsMeals` to true on every account whose `TaxFormLine` is 21.
2. In `Down`, after `TaxFormLine` is restored, set it back to 21 for accounts with `IsMeals` true whose `TaxLineId` is `1120S-20`.
3. Add one line to `wiki/entities/data-and-migrations.md` saying the migration keeps the meals flag. Add one line to `wiki/entities/tax-maps.md` saying books seeded before this PR have no book-settings row until setup (prompt 10) records the chart and year.
4. If Docker is installed, run `docker compose -f OfflineCPA/docker-compose.yml build backend` and paste the last lines. If it isn't, say "Docker not available" and change nothing else.

## Tests first (tdd): each failing once, then passing

- A test that runs the migration's SQL path, or checks the generated SQL, shows an old value 21 ends up with `IsMeals` true, and `Down` brings back 21.

## Budget

- Counted tokens are uncached input plus output. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- Never name a vendor or model.

## Facts (Veeresh's source rules)

- Verify every external fact (IRS line, threshold, standard, library behavior, version) against a primary source before you write it. Copies of one origin count as one source.
- Tag each one inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Not legal or tax advice: frame IRS items as recordkeeping for a CPA.

## How to run this

- The main session plans, builds, integrates and verifies. Use no helper at all for this fix. Never name a specific model in code, docs or commits.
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

- Conventional Commits, for example `fix(tax): keep the meals flag when migrating tax lines`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Push new commits to `feat/tax-maps` only and keep PR 50 a draft. Never merge. Update the PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", then the test counts.
