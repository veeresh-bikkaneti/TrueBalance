# TrueBalance delivery plan, Dec 12 2026

Goal: a usable Windows MVP in four slices, then Release 3. Quality and security gates stay exactly as they are; what changes is how many times a slice has to stop and wait for a person.

Main is `b254ae3` (M8 backups, merged Dec 4). Release 1 and Release 2 are on main. The board is `backlog.md` next to this file; `Plan:` at the end of each item's Evidence names its slice.

## Why delivery stalls

| # | Finding | How we know |
|---|---|---|
| 1 | Nothing has merged for 8 days. The six wave-1 prompts (Dec 4) and the two-session fallback (Dec 7) were never started: none of their branches exist. | [Tested] `git log`, `git ls-remote`, Dec 12 |
| 2 | Almost every slice needed outside fix rounds: M4 to M8 took 8 fix prompts for 5 slices, and 20 of the 91 prompt files are fix prompts. Each round costs a paste, a run, a relay, a review and another paste. | [Tested] prompt folder file names |
| 3 | A slice needs about six human touches (paste, mockup OK, relay report, paste fix, relay again, merge yes). A six-session wave asks for about 30 at once, which is likely why the bigger wave never started. | [Inferred] from the working notes |
| 4 | The merge gate is red: main's Windows job failed on `b254ae3` because one backup restore test fails only some of the time. The same test passed on the PR 79 head and on PRs 84 and 85. | [Tested] CI logs, Dec 4 and Dec 7 |
| 5 | Nobody has run the exe on a real Windows PC yet (W1 is still open), and the council thinks a downloaded exe opens with no screens (BG-001). | [Inferred] BG-001 is read from the code, not run |
| 6 | The Dec 4 council added 76 bug and tech-debt items to the 27 shipped features, with no cut line, so everything looked like MVP work. | [Tested] board file and council notes |
| 7 | 16 open PRs, 15 from Dependabot, at least 3 of them failing CI, plus about 45 old merged branches. Noise, not a blocker. | [Tested] GitHub API, Dec 12 |

The repo's history starts Oct 4 2026 [Tested]; anything earlier isn't visible from here.

## What changes

1. **Three sessions now, one paste each.** S1, S2 and S3 own different files and run side by side. S4 starts after S2 merges, because both touch the import and expense screens.
2. **Sessions fix their own Musts.** Each prompt now has a "Done means" block: the reviewers run, every Must is fixed and rechecked (up to 2 loops) before the report, and the PR body carries the reviewer table. Target: no outside fix rounds. I only send a short fix note when a Must slipped through.
3. **No report relay.** I read each PR on GitHub. Pasting reports is optional.
4. **Mockup waits don't stop work.** A session keeps building everything with no screen while it waits for one word: OK.
5. **The gate gets fixed first.** S1's first commit finds the root cause of the flaky restore test (no retries, no skips), so the other two sessions merge against a trustworthy Windows job.
6. **A hard cut line.** MVP is S1 to S4. Release 3 and Later items aren't touched until the Windows check passes.
7. **One merge message per ready PR.** For example `yes, merge PR 88`, in plan order.

## The slices

| Slice | Delivers | Board items | Caps | Estimate |
|---|---|---|---|---|
| S1 Release you can trust | Green Windows CI; exe carries its screens; encrypted SQLite only; masked, capped logs; crash dialog; WebView2 services off where Microsoft's docs allow; versioned draft release with SHA256SUMS; lock files and pinned actions; README, walkthrough and AGENTS.md match main | BG-017, BG-001 to 003, TD-003, TD-018 to 022, TD-024, TD-057 to 059, TD-062 to 064, TD-074, TD-075, TD-077 | 380k, 95 turns | 290k [Inferred] |
| S2 Books you can trust | Journal entries and reversals; accounts with registers and search; opening balances; complete charts and Add account; transfers and card payments posted once; splits; Expenses purpose box saves; card account picked | TD-006, TD-007, TD-009, TD-010, TD-012, TD-016, TD-025, TD-026, TD-031, TD-054, BG-004, BG-005 | 460k, 115 turns | 360k [Inferred] |
| S3 Reports and year end | Reports and the CPA packet on screen; date ranges; close the year; carry balances; 1099 frozen after filing; meals at 50%; accounting basis; audit rows | TD-005, TD-013, TD-014, TD-032, TD-033, TD-035, BG-006, BG-007, BG-009 | 400k, 100 turns | 300k [Inferred] |
| S4 Daily flow | Post all; batch details; real running balance; Esc and year-picker fixes; plain labels; one step system; Home that shows what needs you; readable contrast; accessibility checks; missing screen tests | BG-008, BG-011 to 016, TD-027, TD-048 to 052, TD-055, TD-056, TD-060, TD-061 | 330k, 85 turns | 250k [Inferred] |

Wave A caps add up to 1.24M tokens (about 950k estimated); with S4, 1.57M caps (about 1.2M estimated) [Inferred]. Each session reports its own cost on its last line and stops to ask before passing its cap.

## What I cut or moved, and why

- **Agent workflows (A2, TD-066): deferred to Release 3.** They help agents, not users. A2's docs fixes moved into S1.
- **Posting fixes moved from S4 into S2.** Transfers counted twice and a purpose box that ignores typing make the books wrong, so they belong in the MVP's first wave.
- **Release 3 (after the MVP check):** reconciliation (TD-069), vault cleanup and key rotation (TD-068), per-year purge (BG-010), name masking (TD-067), 1099 and mileage rules (TD-044, TD-046), the tax-ID choice (TD-045), one migration set (TD-023).
- **Later:** S-corp shareholder register, estimated tax, fixed assets, home office, sales tax, inventory, received 1099s, rules screen, receipt threshold, book-to-tax schedules, invoices and bills (TD-034, TD-037 to 043, TD-072, TD-073, TD-076). The MVP is cash-basis books; S3 states the basis on every report.
- **Payroll** stays "recorded, not run" (S2's journal entry template), as already decided.

## Gates that don't move

- CI's five checks green on the PR head, Windows included. CI is the backend gate.
- PII masking and no-leak tests pass; no full tax ID, path, key or fixture PII in any response, log, CSV, export or audit row.
- Loopback only, own origin, per-launch token, strict CSP; no outbound network outside the network gate; no telemetry and no AI.
- Encrypted SQLite is the only desktop store (S1 enforces it).
- Every new or changed screen has a mockup Veeresh OKs before its code.
- Two cheaper-tier domain reviewers per slice, every Must fixed inside the session.
- Every delivery ends by marking this board.
- PRs stay draft; each merge needs Veeresh's yes that names the PR.

## Veeresh's steps, the fewest possible

1. Say yes to merge the board PR.
2. Open three cloud sessions and paste S1, S2 and S3 (launch sheet `STEP-2026-12-12-mvp.md` in the prompt zip).
3. Reply OK, or your changes, to the ledger and reports mockups when S2 and S3 post them.
4. Reply `yes, merge PR n` when I say each PR is ready: S1, then S2, then S3.
5. After S2 merges, paste S4 and OK the Home mockup; merge it when ready.
6. Run the 10-minute Windows check (`W1-windows-smoke-test-local.md`) on the draft release's exe, then publish it as `v1.0.0`.

That is 4 pastes, 3 mockup OKs, 5 merge yeses and one Windows check, for the whole MVP.

### Your calls, no rush

- **License (TD-077):** S1 adds a LICENSE only if you name one in that session. The README calls TrueBalance open source, and without a LICENSE nobody may legally reuse the code.
- **Open PRs:** PR 85 (minimatch patch) is green and safe to merge. PR 84 (Dec 4 prompt sync) is out of date now; closing it is cleaner than merging it. The failing Dependabot majors can wait for a tooling slice after the MVP. Tracked as TD-079 (Release 3).
