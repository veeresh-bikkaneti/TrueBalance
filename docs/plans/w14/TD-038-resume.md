# TD-038 resume (orchestrator window 3, stopped 2026-12-30)

## Why it stopped
- Bash `git` commands were denied by the permission layer (two attempts, both with git in them). Not retried, not worked around. Without git the run cannot check origin/main ancestry, commit after each step, push, update the PR, or open the PR for review.
- Model tiers (latest owner instruction, wins over earlier ones): orchestrator, builder, writer, council, QA = haiku. Architect reviewer = sonnet (mid-tier), not opus. Points split between council and reviewer go back to the main session for the advisor, listed in the report.
- Nothing was spawned, so no seat ran under the wrong model.

## Done this window (no commits, no pushes)
- Read: W14d doc (Decisions 1-13), the previous version of this note, TD-038 plan and rulings 1-6. AGENTS.md is in the owner's system reminder in full (sections 1-7); its rules must go to every seat.
- Server files exist in the worktree: Domain `TaxPayment.cs`, `Shareholder.cs`; Application `TaxPayments/` (TaxPaymentUseCases, TaxPaymentRules, TaxPaymentCsv, ShareholderUseCases, TaxPaymentModels); `EfTaxPaymentStore.cs`; `Backend/Endpoints/TaxPaymentEndpoints.cs`.
- Route tests exist in `OfflineCPA/tests/TrueBalance.Tests/TaxPayments/TaxPaymentRouteTests.cs` (15 facts): sole proprietor posts owner draw once; overpayment and personal account post nothing; federal and state totals apart; S corp distributions and company federal rules; household record-only link; post then import = one entry; linked debit; wrong-account refusal; change reverses once; linked retag only; locked-period refusal; attached paper must exist; delete reverses once; closed period refuses a new posting.
- Upgrade test exists: `OfflineCPA/tests/TrueBalance.Tests/Sqlite/TaxPaymentsUpgradeTests.cs`. Not checked yet that it opens books made on main d293933.
- Frontend paths seen: `OfflineCPA/frontend/src/shared/EntryChoice.tsx`; feature routes at `OfflineCPA/frontend/src/features/<name>/route.tsx` (they use `section: 'main'` or `'setup'`); paper upload call is in `OfflineCPA/frontend/src/features/papers/api.ts`.
- Backend full suite (run 1, `dotnet test OfflineCPA/tests/TrueBalance.Tests/TrueBalance.Tests.csproj`): PASSED. Log line: `Passed!  - Failed: 0, Passed: 1391, Skipped: 3, Total: 1394, Duration: 5 m 52 s`; run 1 exit code 0. Run 2 overwrote the same log file and failed with EXIT=1 because run 1's testhost locked `TrueBalance.Tests.dll` (MSB3027); run 1's testhost (PID 38728) exited afterwards. The log is mixed, so rerun alone on a fresh log before using the number in a PR.

## Not verified yet
- origin/main is an ancestor of HEAD (needs git).
- Docker Desktop running (not checked; the one combined command was denied).
- `RouteSection` definition and whether a year-end section exists (grep output was truncated; no `yearEnd` seen yet).
- IRS sources for help lines (`docs/research/verified-facts.md` not yet read for them).

## Left, in order
1. Preflight: ancestor check, Docker, backend suite result (rerun alone), upgrade test from main d293933.
2. Help-line text: tag from `verified-facts.md`; the Product Owner seat fetches only missing irs.gov sources; drop any line with no source.
3. Builder (haiku), one small step each, typecheck/lint/tests and a commit after each:
   a. move paper upload call to `shared/`; b. estimated-tax api and route; c. list and totals; d. closed "Add payment" form; e. change and delete; f. screen test from JSON captured from the real route. Layout check uses seeded payments with the form open. Keep `min-width:0` on `.menu ol` and `.menu li`.
4. Full checks and `test:layout` (390-1920, zoom 1/1.25/1.5, light/dark, 0 overlaps). Push.
5. Council (haiku): CPA, bookkeeper, accessibility, Product Owner; each states persona, sources and vote. One shared evidence pack, clean-context parallel seats, scoped re-votes. Architect reviewer (sonnet) checks the diff against the ADRs and AGENTS.md. Points split between council and reviewer go to the advisor, listed in the report.
6. Black-box QA (haiku), kill at 150k. Read the data-folder code first; run Backend.dll with a temp folder inside the worktree; never launch TrueBalance.exe; hash the owner's real books folder before and after.
7. Pstack steps (AGENTS.md section 4) before the PR is reported ready for review. Wiki read order per AGENTS.md section 5; `wiki_lint` clean. Board tick with evidence, `python3 .agent/scripts/roadmap_counts.py`, TD-330 row, CHANGELOG [Unreleased], docs/ rebuild in Docker, push, this note updated for TD-039.

## Owner to confirm
- Git works from the main session (this note was committed there); only the subagent calls were denied, cause unknown. Say if that block is deliberate.
- Ruling 3 (editing a linked amount) and ruling 5 (household bank-entry picker, not in the mockup).
- Budget: earlier windows do not count against a new cap.

## Resume
"Read docs\W14d-estimated-tax-payments-local.md and .worktrees\w14d\docs\plans\w14\TD-038-resume.md, then continue with a new cap of 4M and 40 turns. Orchestrate per AGENTS.md. No extra orchestrator subagent. Screen first." (Run /model haiku first.)
