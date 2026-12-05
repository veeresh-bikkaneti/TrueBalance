# TrueBalance prompt 06c: close the masking gaps left after PR 51

Phase: P1 fix | Branch: `feat/pii-detector-gaps` | Token cap: 150k counted | Estimate: 100k | Helper seats: 1 (a cheaper-tier reviewer; the main session builds)
Depends on: **PR 51 merged.** Do not start before that. Branch from `main` after the merge. Run it after 06b's push, alone; the fences below still hold while other PRs are open.

You are working in the TrueBalance repo. This prompt is self-contained. Do this one PR only. Backend, tests and docs only: add no UI, no migration and no column.

## Why

PR 51 masks much more, but the architect ran the full detector list on fake values after it [Tested], and these still come out raw:
- `Pay by check 1234 5678 9012 3456` (a card-shaped run that fails the card check, after a list label);
- `DOB 04/12/80`, `DOB - 04/12/1980`, `DOB: April 12, 1980`;
- `742 Jean-Luc Road`, `12 Green Valley`, `100 Martin Luther King Jr Blvd`, `Rural Route 2 Box 15`, and the `Apt 4` in `PO Box 12 Apt 4`;
- phone numbers (`402-555-0182`, `(402) 555-0182`) and email addresses (`jane.doe@example.com`), which no detector covers. `docs/privacy/masking-coverage.md` lists them as not detected.

Real cards that pass the Luhn check are already masked, even after a list label [Tested].

## Before you start

- This prompt sits in `.scratch/tb-prompts/` inside the repo. Make sure `.scratch/` is listed in `.git/info/exclude` (add it if not), so nothing there is ever committed.
- If they exist, remove the leftover swarm worktrees with `git worktree remove ../tb-06b`, `../tb-06c` and `../tb-07b`, then `git worktree prune`. Delete the local branches `feat/pii-vault` and `feat/pii-detector-gaps` only if `git log origin/main..<branch>` shows no commits.
- Keep `memory/swarm-s1-06b-06c-07b-resume.md` and anything else the swarm run left out of every commit. Check `git status` before each commit.

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/entities/pii-masking.md`, `docs/privacy/masking-coverage.md`, then `OfflineCPA/src/Infrastructure/Pii/Detectors/` (`BankAccountNumberDetector.cs` `IsLabeledList`, `DateOfBirthDetector.cs`, `StreetAddressDetector.cs`, `PiiDetectors.cs`), `OfflineCPA/src/Domain/Pii/PiiType.cs`, `PiiPolicy.cs`, and `tests/TrueBalance.Tests/Pii/PiiCoverageTests.cs`.

## Change

1. **Card-shaped runs after a list label are masked.** Veeresh's rule: four groups of exactly 4 digits stay masked even after `Invoice`, `Check`, `Order` and the other list labels. Also mask the other card layouts (4-6-5 and 4-6-4) after a label. All other labeled lists keep the PR 51 rule. Accept the trade-off: a list of exactly four 4-digit check numbers gets masked too, which is the safe direction.
2. **Dates of birth:**
   - Allow a dash or a colon, with spaces, between the label and the date (`DOB - 04/12/1980`).
   - Accept two-digit years (`04/12/80`).
   - Accept month names and their three-letter forms (`April 12, 1980`, `12 Apr 1980`).
   - Keep "only after a label": a plain statement date stays readable.
3. **Addresses:**
   - Name words may hold a hyphen or an apostrophe (`Jean-Luc`, `O'Brien`), and there may be up to five of them.
   - Add `Jr`, `Sr` and ordinals (`5th`) as name words.
   - Add `Valley`/`Vly` and the other USPS Publication 28 Appendix C1 suffixes PR 51 left out, with the source link and a confidence tag in the detector comment.
   - Add `Rural Route`, `RR` and `HC` routes with their box number.
   - Take a following unit into a PO box match too (`PO Box 12 Apt 4`).
4. **Phone numbers:** a new `PiiType.Phone` and detector for US numbers (10 digits with dashes, dots, spaces or brackets, an optional `+1` or `1`, and an optional extension). Its token keeps no readable digits. Rank it in `PiiPolicy` after SSN and EIN and before account numbers. The account detector already skips phone shapes; the phone detector now masks them instead of leaving them raw.
5. **Email addresses:** a new `PiiType.Email` and detector. Its token keeps no readable part.
6. **One list still:** add both new detectors to `PiiDetectors.All()`, and add fake phone and email values to `Fixtures/FakePii.cs`, so every no-leak test covers them.
7. **Docs and wiki:** update `docs/privacy/masking-coverage.md` and `wiki/entities/pii-masking.md`. List what is still not detected in one plain line each: people's names (no reliable local pattern; prompt 08 protects stored names and tax IDs as fields) [Inferred], and anything else you find.

## Tests first (tdd): each failing once, then passing

Fake values only, from the shared fixtures:
- each raw string in "Why" comes out masked;
- `Invoices 1001 1002 1003 1004 1005` and `Check 1001` stay readable, and `Statement date 04/12/1980` stays readable;
- `Checks 1001 1002 1003 1004` is masked (the accepted trade-off);
- a phone number and an email inside a statement memo are masked, and an amount like `$402.55` is not;
- the detector-list test still passes with nine detectors, and every existing no-leak test passes.

## Running beside 06b and 07b (ownership fences)

06b may run at the same time on `feat/pii-vault`, and 07b on `feat/tax-maps` (PR 50).
- **06c owns:** `OfflineCPA/src/Infrastructure/Pii/Detectors/`, `PiiModule.cs`, `OfflineCPA/src/Domain/Pii/`, the detector, policy and coverage tests under `tests/TrueBalance.Tests/Pii/`, `Fixtures/FakePii.cs`, `docs/privacy/masking-coverage.md` and `wiki/entities/pii-masking.md`.
- **06b owns:** the vault, upload and import code and their tests (including `ImportNoLeakTests`), the rest of `Infrastructure/Pii/`, `Infrastructure/Vault/`, `docs/privacy.md`, and the uploads, import and PII-boundary wiki pages.
- **07b owns:** `Account.cs`, the seeds, the seeder, `tax-maps/`, `TaxMaps/`, the DbContext, `ci.yml`, `wiki/index.md`, the chart and data wiki pages, and the only migration.
- 06c needs no change to `Program.cs`. If you think it does, stop and ask Veeresh.
- If 06b or 07b merges first and GitHub shows a conflict, make `feat/pii-detector-gaps-2` from the latest `main` and cherry-pick your commits. Open a new draft PR that says it replaces the old one, then close the old one. No rebase, no force push, no `git merge`.

## Budget

- Counted tokens are uncached input plus output, for the main session and every helper together. Cached input is reported but not counted.
- Build in the main session. Start no builder helper: on 2026-11-27 each helper used 43k to 75k counted tokens re-reading the repo before it wrote anything. This overrides the main-session scope line in `AGENTS.md` section 3 for this PR only.
- Keep every file you create inside the repo. Do not read or write outside it, and never create a worktree outside it.
- `AGENTS.md` section 3 holds the rules; this header's cap wins. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- If you can't measure the main session's tokens, say so on line 1 of the report, not only in the footer.
- The reviewer reads only the diff and this Change list, gets at most 6k, reports one accept or reject line per item, and runs once.
- If the cap gets close, finish items 1 to 3 first, push, and report 4 to 7 as left.
- Never name a vendor or model.

## Facts (Veeresh's source rules)

- Verify every external fact (IRS line, threshold, standard, library behavior, version) against a primary source before you write it. Copies of one origin count as one source.
- Tag each one inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Not legal or tax advice: frame IRS items as recordkeeping for a CPA.

## How to run this

- The main session plans, builds, integrates and verifies. The only helper is the reviewer named in the header. Never name a specific model in code, docs or commits.
- Orchestration (Veeresh, 2026-11-27): if the Cursor `orchestrate` plugin is installed, run this prompt through its Orchestrator with these pstack steps, in this order: `pstack:sharpen`, `pstack:ralph` (iterate until the gates pass, at most 3 iterations), `pstack:swarm` (slices run in the main session, no builder helper, nothing outside the repo), `pstack:correct`, `pstack:architect`. Then tdd (failing test first; run only the narrow regression the gates need) and unslop (PR body, docs, comments). If the plugin or a step isn't installed, do that step inline and say so in the report.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. No network calls, CDNs, telemetry or AI SDKs. Fake data only in tests and fixtures. Docs describe only what the code does.

## Gates (paste every output)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: paste the counts, with the total on `main` before your first commit.
- `python3 .agent/scripts/wiki_lint.py`, run from the repo root, passes with no STALE entries after you update the wiki pages you own.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on the draft PR.

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per Change item, tests run with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.

## Git

- Conventional Commits, for example `fix(pii): mask card-shaped runs after a list label`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Open one draft PR and never merge. PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", then the test counts.
