# TrueBalance prompt 06c-fix: stop the address detector eating ordinary memos

Phase: P1 fix | Branch: push to `feat/pii-detector-gaps` (PR 53) | Token cap: 60k counted | Estimate: 35k | Helper seats: 0 (the main session does it; the architect already reviewed PR 53)
Depends on: PR 53 open at `2559a42`. Start now.

You are working in the TrueBalance repo. This prompt is self-contained. Push to PR 53 only. Backend tests and docs only.

## Why

PR 53 closes every leak it was asked to [Tested]. But with 444 suffix forms and a case-insensitive match, ordinary memo text now reads as a street address, and memos are stored masked, so the words are lost for good. The architect ran these through the full detector list on PR 53 [Tested]:

- `Paid 12 invoices this is late` became `Paid [ADDR] late`
- `Paid 50 to John via Zelle` became `Paid [ADDR] Zelle`
- `ZELLE PAYMENT 50 TO JOHN VIA APP` became `ZELLE PAYMENT [ADDR] APP`
- `Bought 2 bottles of vitamin C`, `Paid 3 invoices for the club`, `Refund 25 for order at the mall`, `Coffee 4 cups at the mill`, `Lunch 3 people at Pine Key`, `Uber 2 trips to the airport way`, `Bought 10 tickets for the course` were each masked from the number to the end
- `Transfer 500 from savings via online banking`, `Paid 1200 rent for the park space` and `Paid 100 for the union dues` lost the amount and most of the words

## Before you start

- This prompt sits in `.scratch/tb-prompts/` inside the repo, and `.scratch/` is in `.git/info/exclude`. Also add `.claude/`, `docs/*.zip` and `docs/04b-fix-masking-review.md` to `.git/info/exclude` if they are untracked, so none of them is committed. Keep every file inside the repo.

## Read first, and nothing else until you need it

`OfflineCPA/src/Infrastructure/Pii/Detectors/StreetAddressDetector.cs` and `OfflineCPA/tests/TrueBalance.Tests/Pii/PiiGapTests.cs`.

## Change

1. **Name words are not function words.** None of the one to five words between the house number and the suffix may be a common English function word, in any case: `a`, `an`, `the`, `to`, `for`, `of`, `at`, `from`, `via`, `in`, `on`, `by`, `with`, `and`, `or`, `this`, `that`, `is`, `was`, `per`. Real street names almost never hold them [Inferred]; memos almost always do.
2. **Drop the shortest ordinary-word suffixes:** `C`, `Un`, `Is`, `Iss` and `Via`. Say in the detector comment that addresses on an island or viaduct written only with those short forms are no longer caught, and list that in `docs/privacy/masking-coverage.md`.
3. Keep every other suffix, and keep every leak test in `PiiGapTests` passing unchanged.
4. Update `wiki/entities/pii-masking.md` in one line.

## Tests first (tdd): each failing once, then passing

- Every memo in "Why" comes out unchanged.
- These stay masked: `742 Evergreen Terrace`, `742 Jean-Luc Road`, `12 Green Valley`, `100 Martin Luther King Jr Blvd`, `1600 PENNSYLVANIA AVE NW`, `Rural Route 2 Box 15`, `PO Box 12 Apt 4`, `742 Example Street, Apt 4`.
- Every existing test passes.

## Budget

- Counted tokens are uncached input plus output. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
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

- Conventional Commits, for example `fix(pii): stop street addresses matching ordinary memo text`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Push to `feat/pii-detector-gaps` (PR 53) only and never merge. PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", then the test counts.
