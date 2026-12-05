# TrueBalance fix prompts: index

Written 2026-11-19 from the TrueBalance review (`docs/research/review.md`). One prompt per draft PR. Paste each prompt inline into your local agent, in order, after the previous PR is merged. Every prompt carries the full rules block (budget, orchestration, pstack, engineering, facts, git, report format), so each stands alone.

Total: 44 prompt files (3 step 1 stories + step 1 launch note + earlier numbered prompts, research, chores and fixes). Story caps and estimates are on the story map; step 1 caps add up to 220k, estimates 140k.

## Status on 2026-11-25 (revised by the architect review)

| Item | State |
| --- | --- |
| 00 baseline tests and CI | Merged (PR 13) |
| 01 migrations and charts of accounts | Merged (PR 23). Left main's backend build red (`ToHashSetAsync`); fixed on PR 26 |
| ADR 0011 local modular monolith | Merged (PR 14). Prompts 03, 04 and 04b revised to fit it |
| Agent refresh and wiki | Merged (PR 15) |
| 02 security hardening | PR 26 open, draft. Fails to build (CS0120) and trips GitGuardian. Use the revised prompt 02 to finish it |
| Branches already in main | `docs/handoff-plan`, `chore/baseline-tests`, `fix/migrations-and-coa`, `chore/agent-refresh-wiki-skills`, `docs/adr-0011-local-modular-monolith`: 0 commits ahead of main, safe to delete |
| Dependabot | 17 open single-package PRs; replace with grouped updates (D1) |

## Merge order from here (release chain)

Zip naming: each build is `truebalance-prompts-YYYY-MM-DD-HHMM.zip` (Central time); use the newest one. Older zips stay as they were.

Status 2026-12-02 8:25 PM CT: Veeresh asked that every prompt from now on also uses dyl-stack (Cursor plugins repo, layered on pstack). M5 and M6 now run in `/dyl-mode`, add a `/dyl-review` pass (normal, not deep) in step 5, and use `/dyl-ready-pr` only for conflicts and CI, keeping the PR a draft.

Status 2026-12-02 7:45 PM CT: R1 merged as PR 75 (main 867f7f7, CI green). Veeresh OKed the redesigned paper intake screens (modern Windows app window, left menu, live paper preview). Ready to paste: `M5-paper-intake-cloud.md` (readers for PDF, Word, saved web page, text, CSV and OFX; rule-based kind suggestions; saved templates replacing CSV profiles; statements end to end; the new look for the whole app; 260k / 85 turns). `M6-trips-expenses-cloud.md` (trip logs, expense reports, receipts, mileage log and expenses screens, two new reports; 220k / 75 turns) runs after M5 merges. Still his: `W1-windows-smoke-test-local.md` on his PC.

Status 2026-12-02 5:56 PM CT: ready now: `W1-windows-smoke-test-local.md` (local Claude Code on his Windows PC, checks the CI exe) and `R1-csv-safe-exports-cloud.md` (refreshed for main 0ccbc92 and the .NET 8 pin). They can run at the same time.

Status 2026-12-02 5:55 PM CT: PR 74 (M4, Windows app) merged as 0ccbc92; main CI green incl. windows. MVP slices M1-M4 all on main. Left: R1 CSV safety, Windows PC smoke test. PRs 63 and 65 closed. Note: repo now pins .NET 8 SDK (global.json); prompts must install it when missing.

Status 2026-12-02 4:49 PM CT: PR 74 fix round 1 at 7a6338f re-reviewed: items 2-6 good; Windows test step ran zero tests. `M4-fix2-cloud.md` (35k / 14 turns) fixes it. Then merge on his yes.

Status 2026-12-02 2:17 PM CT: PR 74 (M4) reviewed; needs one fix round, `M4-fix-cloud.md` (80k / 30 turns), pushed to the same PR. Then merge on his yes.

Status 2026-12-02, later (supersedes the 10:50 line): M4 revised. The books file is now encrypted as a whole (SQLite3 Multiple Ciphers, `SQLite3MC.PCLRaw.bundle`, MIT), opened by a key the vault passphrase unlocks, and the masking key is no longer a plain file on Windows. Lock closes the books. Cap 210k / 70 turns. Ready to paste side by side: `M4-windows-app-cloud.md` and `R1-csv-safe-exports-cloud.md`. A session already running the older M4 gets `M4-amendment-encryption-cloud.md` pasted in.

Status 2026-12-02 10:50 AM CT: M1 (PR 67), reports (PR 70), M3 (PR 71) and M2 (PR 73, replacing 72) are merged; main 7fbcabc, CI green. Ready to paste: `M4-windows-app-cloud.md` (TrueBalance.exe, SQLite by default, Windows CI job, trust statement; 190k / 65 turns) and `R1-csv-safe-exports-cloud.md` (CSV formula safety). They touch different files and can run side by side. M4 ships the database file without whole-file encryption, pending Veeresh's OK.

Status 2026-12-02 CT: M1 merged (PR 67, main f4abee4). Ready to paste, each in its own cloud Claude Code session: `PR68-fix-cloud.md` (rebuilds PR 68 on new main and replaces it), `M2-lock-and-vendors-cloud.md` (steps 2 and 6, 170k / 60 turns) and `M3-papers-privacy-sort-cloud.md` (steps 3 to 5, 160k / 55 turns). M2 and M3 touch different files and can run side by side, and Veeresh OKed mockup steps 2 to 6 (`mockups/mvp-screens.html`) on 2026-12-02, so both can run now. M4 (Windows app) comes after M2 and M3 merge. PRs 63 and 65 can close (M2 and M3 rebuild them).

Status 2026-11-30 CT: he now runs prompts in cloud Claude Code (web), so new prompts are fully self-contained. The rest of the MVP is regrouped into four bigger vertical slices, one PR each: M1 open safely and set up books (S5.1.2 + S3.6.3 + S5.2.1, `M1-open-safely-cloud.md`, ready), M2 lock and 1099 vendors (S3.3.1 + S3.4.1), M3 papers, privacy check, sort and post (S2.2.1 + S2.2.2), M4 Windows app (S6.1.1 + S3.5.1). M2 to M4 prompts come after M1 merges. The per-story prompts and STEP3 stay as reference. Next: merge PRs 62 and 64, then paste M1. Audit: `audit-2026-11-30.md` beside the prompts folder. Earlier, 2026-11-28 11:45 AM CT: MVP is one Windows app (TrueBalance.exe, server on 127.0.0.1, screens in its own window); Docker and browser-only later, S0.2 parked. Next: merge PRs 62 and 64, then STEP3-mvp-launch.md. PRs 63 and 65 to be closed and rebuilt in wave 2. Earlier 2026-11-28: step 1 done (PRs 54, 55, 56, 61); step 2 prompts ready (STEP2-launch.md). 2026-11-27 10 PM CT: PR 54 merged as fc040a4; PR 55 in review; S3.3.2 split into S3.3.2a and S3.3.2b with a turn-cap budget gate. 2026-11-27 5:25 PM CT: PRs 27 to 32, 38, 44 to 53 merged; main 98dee70, CI green. 13 superseded Dependabot PRs closed. PR 26 closed (replaced by PR 30).

1. Done: PR 29 (A1), PR 28 (03 + 03b), PR 30 (C1: D2 plan sync + 02 security, with C1-fix).
2. D1 Dependabot groups (PR 32), then D1b lockfile fixes, then close the Dependabot PRs D1b lists. W1 (code wiki) is done (PR 31).
3. Then 04 and 07 in parallel, then 04b, then 05, as before. A1's findings may add fix rows.

Before each merge the PR must contain the latest main (GitHub "Update branch"); agents never run `git merge`.

| # | Prompt | Phase | Branch | Cap | Estimate | Depends on |
|---|---|---|---|---|---|---|
| 00 | [Clean baseline and test harness](00-baseline.md) | P0 | `chore/baseline-tests` | 60k | 35k | Done (PR 13). |
| 01 | [Database migrations, starter chart of accounts, API address](01-migrations-coa.md) | P0 | `fix/migrations-and-coa` | 80k | 50k | Done (PR 23). |
| 02 | [Finish the security hardening branch (revised)](02-security-hardening.md) | P0 | `fix/security-hardening-v2` (replaces PR 26) | 50k | 32k | Covered by C1 (PR 30, merged as b6f08a2). |
| R1 | [Competitor and open-source research](R1-competitor-research.md) | Research | `docs/r1-competitor-research` | 300k | 200k | Ran twice: PR 27 plus a second report. Merge with R1b. |
| R1b | [Merge both R1 results and add IRS recordkeeping and filing readiness](R1b-merge-research.md) | Research | `docs/r1-competitor-research` (PR 27) | 220k | 155k | Done 2026-11-25 (54fe5e5); Part 2 needs R1b-fix. |
| R1b-fix | [Correct Part 2 IRS facts and tags](R1b-fix-irs-part2.md) | Research | `docs/r1-competitor-research` (PR 27) | 60k | 35k | Done 2026-11-25 (988402f); Direct File still wrong. |
| R1b-fix2 | [Correct Direct File and Free File](R1b-fix2-direct-file.md) | Research | `docs/r1-competitor-research` (PR 27) | 15k | 8k | Done; PR 27 merged 2026-11-25 (23c9245). |
| W1 | [Turn the LLM wiki into a code map agents read before the code](W1-code-wiki.md) | Chore | `docs/code-wiki` | 110k | 70k | Done: PR 31 merged as 2d582fd. |
| C1 | [One PR for D2 and 02](C1-one-pr-sync-and-security.md) | P0 + Chore | `chore/sync-and-security-2026-11-25` | 90k | 62k | Done: PR 30 merged as b6f08a2; PR 26 closed. |
| C1-fix | [Point the compose backend at the database container](C1-fix-compose-db-host.md) | P0 fix | `chore/sync-and-security-2026-11-25` (PR 30) | 20k | 12k | Done in PR 30 (8d44a21). |
| D2 | [Sync repo plan and AGENTS.md, add council roles](D2-sync-plan-and-agents.md) | Chore | `docs/sync-plan-2026-11-25` | 40k | 30k | PR 29 merged. |
| 03b | [Close ledger core gaps on PR 28](03b-ledger-gaps.md) | P0 | `feat/ledger-core` (PR 28) | 90k | 55k | Done: PR 28 at ff13ea5. |
| A1 | [Feature board and architecture consistency review](A1-feature-board-arch-review.md) | Architecture | `docs/feature-board-arch-review` | 120k | 80k | Done: PR 29 at c5e0caf. |
| D1 | [Group Dependabot updates](D1-dependabot-groups.md) | P0 chore | `chore/dependabot-groups` | 15k | 10k | Done: PR 32 opened 2026-11-26. |
| D1b | [Apply pending patch and minor bumps in the frontend lockfile](D1b-frontend-lockfile-fixes.md) | P0 chore | `chore/frontend-lockfile-fixes` | 25k | 15k | Done: PR 38 merged as 5a3a86b; 13 Dependabot PRs closed. |
| 04-fix | [Close four gaps in the network gate](04-fix-gate-review.md) | P0 fix | `feat/ports-and-network-gate` (PR 44) | 30k | 20k | Done: d41ef5a (fix 4 needs 04-fix2). |
| 04-fix2 | [Make the sentinel's own-socket filter work](04-fix2-sentinel-inodes.md) | P0 fix | `feat/ports-and-network-gate` (PR 44) | 15k | 8k | Done: 4b1670b; PR 44 merged as 9d36547. |
| 04b-fix | [Close five gaps in the PII masking core](04b-fix-masking-review.md) | P0 fix | `feat/pii-masking-core` (PR 45) | 60k | 45k | Done at 49a0f20 (snapshot removed). Its separator change caused 1 regression and 2 more gaps; fixed by an in-session follow-up at 3154cb5 (all 3 hold). |
| 03 | [Ledger module with locked entries and in-process events (revised)](03-ledger-core.md) | P0 | `feat/ledger-core` | 160k | 110k | Prompts 02 and R1 merged (R1 ledger section required). |
| 04 | [Ports and adapters boundary plus network-off gate](04-ports-network-gate.md) | P0 | `feat/ports-and-network-gate` | 100k | 65k | Done: PR 44 merged as 9d36547. |
| 04b | [PII masking core before import](04b-pii-masking-core.md) | P0 | `feat/pii-masking-core` | 90k | 60k | Done (PR 45 as 0c8d3e2). |
| 05 | [Staged statement import: parse, preview, review, post](05-statement-import.md) | P0 | `feat/statement-import` | 120k | 80k | Done (PR 46 as 2162ed7). Ran over its cap: helpers alone 208k. |
| 05b | [Confirm each bank's sign layout once, prove it with the balance](05b-import-sign-layout.md) | P0 follow-up | `feat/import-sign-layout` | 60k | 40k | Done (PR 47 as 994f008). Its two gaps go to 05c. |
| 05c | [Read card balances as owed, discard a wrongly staged batch](05c-import-card-balance-and-discard.md) | P0 follow-up | `feat/import-card-balance-discard` | 60k | 40k | Done (PR 48 as f859ac9; follow-up fix PR 49 as 7cb49cf). |
| 06 | [PII sanitization layer, encrypted vault and no-leak tests](06-pii-layer.md) | P1 | `feat/pii-layer` | 120k | 85k | Part 1 done: PR 51 (items 1 to 3 and 8, plus 06-fix) merged as 0957aab. Remaining gaps go to 06c, vault to 06b. |
| 06-fix | [Close the PR 51 masking leaks before merge](06-fix-pr51-masking.md) | P1 fix | `feat/pii-layer` (PR 51) | 35k | 22k | Done at 3538177 (227 tests). Ran over its cap. |
| 06b | [Encrypted document vault](06b-encrypted-vault.md) | P1 | `feat/pii-vault` | 250k | 170k | Done: PR 52 merged as 4383ea7. No migration. |
| 06c | [Close the masking gaps left after PR 51](06c-pii-detector-gaps.md) | P1 fix | `feat/pii-detector-gaps` | 150k | 100k | Done (PR 53 as 98dee70). Adds phone and email. |
| 06c-fix | [Stop the address detector eating ordinary memos](06c-fix-address-memos.md) | P1 fix | `feat/pii-detector-gaps` (PR 53) | 60k | 35k | Done (PR 53 as 98dee70). |
| 07 | [Tax category maps as versioned data, beyond S-corp](07-tax-maps.md) | P1 | `feat/tax-maps` | 120k | 80k | PR 50 (maps, validator and tests only) at 37040e7: additive, CI green; 9 of 22 1120-S lines unverified. Rest goes to 07b. |
| 07b | [Finish the tax maps: verified lines, enum removed, charts mapped](07b-tax-maps-finish.md) | P1 | `feat/tax-maps` (PR 50) | 300k | 200k | Done: merged in PR 50 as 77fab23. |
| 07b-fix | [Carry the meals flag through the migration](07b-fix-meals-flag.md) | P1 fix | `feat/tax-maps` (PR 50) | 40k | 25k | Done: merged in PR 50 as 77fab23. |
| S1 | [Run 06b, 06c and 07b as one swarm](S1-swarm-06b-06c-07b.md) | P1 | three worktrees | 295k in all | 210k | Paused 2026-11-27: blocked on paths outside the repo, and helper start-up passed the caps. Run 07b, 06b, 06c one at a time. |
| S5.1.1 | [App shell with self-registering feature folders](S5.1.1-app-shell.md) | Step 1 | `feat/app-shell` | 80k | 50k | Done: PR 55 merged as 12889fc. |
| S3.4.2 | [Mask memos in the use cases; text fingerprint for addresses](S3.4.2-use-case-masking.md) | Step 1 | `feat/use-case-masking` | 50k | 30k | Done: PR 54 merged as fc040a4. |
| S3.3.2a | [Envelope key and passphrase change](S3.3.2a-vault-envelope-key.md) | Step 1 | `feat/vault-envelope-key` | 70k, 35 turns | 45k | Done: PR 56 merged as 388a964. |
| S3.3.2b | [Recovery code and recover](S3.3.2b-vault-recovery-code.md) | Step 1 | `feat/vault-recovery-code` | 60k, 25 turns | 35k | Done: PR 61 merged as cc5bc72. |
| S3.3.2b-fix | [Ask for the passphrase to make a code; one use per code](S3.3.2b-fix-passphrase-single-use.md) | Step 1 | same branch, PR 61 | 25k, 12 turns | 15k | Done (in PR 61). |
| STEP1 | [Launch the three step 1 stories side by side](STEP1-launch.md) | Step 1 | three worktrees | 220k total | 140k total | Read this first. |
| S0.2 | [Prove the C# core runs in the browser, offline (spike + ADR 0013)](S0.2-browser-host-spike.md) | Later | `spike/browser-host` | 70k, 30 turns | 50k | Parked: browser-only is v2, after the Windows MVP. |
| STEP2 | [Launch step 2: six sessions in two waves](STEP2-launch.md) | Step 2 | six worktrees | 455k total | 307k total | Superseded by STEP3. |
| S0.1 | [Endpoints register themselves; wiki hash refresh](S0.1-endpoint-modules.md) | Step 2 A | `chore/endpoint-modules` | 35k, 15 turns | 22k | PR 62 at cfdec44: reviewed, CI green, waiting on Veeresh's merge yes. |
| U1 | [Upgrade frontend build, test and lint tools](U1-frontend-tooling-upgrade.md) | Step 2 A | `chore/frontend-tooling-upgrade` | 60k, 25 turns | 40k | PR 64 at 38f135c: reviewed, CI green, waiting on Veeresh's merge yes. |
| S2.2.1 | [Steps 3 and 4: choose a folder, then watch the privacy check](S2.2.1-import-screen.md) | MVP wave 2 | `feat/folder-privacy-check` | 110k, 40 turns | 75k | Rewritten 2026-11-28. Old PR 63 to be closed. |
| S3.3.1 | [Step 2: lock screen, slower after wrong tries](S3.3.1-unlock-screen.md) | MVP wave 2 | `feat/lock-screen-v2` | 80k, 30 turns | 55k | Rewritten 2026-11-28. Old PR 65 to be closed. |
| S3.4.1 | [Step 6: 1099 vendors with an encrypted tax ID](S3.4.1-vendor-tax-ids.md) | MVP wave 2 | `feat/vendor-tax-ids` | 120k, 40 turns | 85k | After wave 1 merges. |
| S5.2.1 | [Step 1: set up books with a tax year](S5.2.1-setup-screen.md) | MVP wave 2 | `feat/setup-screen` | 70k, 30 turns | 45k | After wave 1 merges. |
| STEP3 | [Launch the Windows app MVP in three waves](STEP3-mvp-launch.md) | MVP | eight worktrees | 710k total | 485k total | Read this first. |
| S5.1.2 | [Ledger look, bundled fonts and the six-step path](S5.1.2-ledger-theme.md) | MVP wave 1 | `feat/ledger-theme` | 60k, 25 turns | 40k | After PR 64 merges. |
| S3.6.3 | [Only TrueBalance's own screens can talk to the local server](S3.6.3-local-server-lock.md) | MVP wave 1 | `feat/local-server-lock` | 80k, 30 turns | 55k | After PR 62 merges. |
| S2.2.2 | [Step 5: sort and post the masked rows](S2.2.2-sort-and-post.md) | MVP wave 2 | `feat/sort-and-post` | 80k, 30 turns | 55k | After wave 1 merges. |
| S6.1.1 | [One Windows app: TrueBalance.exe in its own window (ADR 0012)](S6.1.1-windows-app.md) | MVP wave 3 | `feat/windows-app` | 110k, 40 turns | 75k | After S3.6.3 merges, best after wave 2. |
| 08a, 08b | Removed: replaced by stories S3.4.1, S3.4.2, F4.2 and F4.3 on the story map. | | | | | |
| 09 | [Bank reconciliation](09-reconciliation.md) | P1 | `feat/reconciliation` | 100k | 70k | Being split into stories on the story map (S2.3.1). |
| 10 | [Setup wizard and main app UI (shell to components)](10-setup-wizard-ui.md) | P1 | `feat/setup-wizard-ui` | 150k | 100k | Prompts 01, 02 and 07 merged (05, 08, 09 for the later screens). |
| 11 | [One-command bootstrap with encrypted local store](11-one-command-bootstrap.md) | P2 | `feat/one-command-bootstrap` | 150k | 110k | Prompts 04 and 06 merged. |
| 12 | [README trust statement, privacy and security docs](12-readme-trust.md) | P1 | `docs/trust-and-privacy` | 60k | 35k | Prompts 06 and 11 merged. |
| 13 | [Encrypted backups and restore](13-backups.md) | P2 | `feat/encrypted-backups` | 100k | 65k | Prompt 11 merged. |
| 14 | [Local receipt reading (OCR) behind the importer port](14-local-receipt-ocr.md) | P2 | `feat/local-receipt-ocr` | 150k | 100k | Prompts 05 and 06 merged. |
| 15 | [Opt-in integration and AI adapters behind the network gate](15-integration-ai-adapters.md) | P2 | `feat/opt-in-adapters` | 120k | 80k | Prompts 04 and 06 merged. |

## Order and parallel lanes

- Done: 00, 01. Running now: R1 research, and 02 (finish PR 26). Everything else, D1 included, waits for R1.
- After 03: 04 (ports and network gate) and 07 (tax maps) can run in parallel.
- After 04: 04b (PII masking core, ADR 0010). After 03 + 04b: 05 (import). After 04b + 05: 06 (PII layer).
- Story steps now set the order: step 1 is S5.1.1, S3.4.2 and S3.3.2a in parallel, then S3.3.2b (see STEP1-launch.md). Steps 2 to 7 are on the story map board.
- 10 (UI) starts after 01, 02, 07; later screens wait for 05, 08, 09.
- After 04 + 06: 11 (one-command bootstrap), 15 (opt-in adapters). After 05 + 06: 14 (OCR).
- After 11: 13 (backups). After 06 + 11: 12 (README trust docs).

## Decisions only Veeresh makes

- Merge each draft PR (agents never merge).
- Approve any UI mockup in prompt 10 before its code.
- Approve library choices flagged by arena in prompts 06, 11 and 14 if the agent asks.

## Notes

- No AGENTS.md budget existed in the repo when these were written; each prompt tells the agent to use the stricter cap if one is added.
- P0 = 00, 01, 02, 03, 04, 05. Shipping those makes TrueBalance a working, safe double-entry ledger with real imports.

- 2026-12-02 9:33 PM CT: M5-fix-pr76-cloud.md, three fixes on PR 76 before merge (table headers unmasked, live map guesser untested, Word zip trusts declared sizes).

- 2026-12-03 6:18 AM CT: M6-fix-pr77-cloud.md, seven fixes on PR 77 before merge (picked credit accounts, paid-with question, match only card-paid, receipts not assumed, no duplicates on re-add, leave a trip out, keep personal trips for total miles).

- 2026-12-03 8:21 AM CT: M6-fix2-pr77-cloud.md, one fix on PR 77 (a picked credit account is cleared when paid-with or the personal-card choice changes; type checked at posting).

- 2026-12-03 9:43 AM CT: M7-release2-cloud.md, Release 2 in one slice (S1.4.1 ledger cleanups, S3.6.1 network list in Settings, S4.2.5 1099 vendor summary with payment links). Screens per mockup r2-screens.html; paste only after Veeresh OKs it.

- 2026-12-03 10:51 AM CT: M7-fix-pr78-cloud.md, eight fixes on PR 78 before merge (matched-expense link never saved, how-paid not correctable, deposits linkable, no FKs or vendor check, duplicate ids 500, dispatcher still new-ed, network counts capped, duplicate field names).

- 2026-12-03 12:37 PM CT: M8-backups-cloud.md, encrypted backup and restore (S6.2.1) with a calendar reminder file, after a bookkeeping review and a backup and security review. Screens per mockup backup-screens.html v3; paste only after Veeresh OKs them.
- 2026-12-03 12:41 PM CT: M8-backups-cloud.md updated: Veeresh OKed the screens; added a domain-expert review step (bookkeeping and backup reviewers, cheaper tier) at the end; caps 200k / 70 turns.
- 2026-12-03 12:43 PM CT: M8-backups-cloud.md updated: backups go to any folder the person picks; the one-drive warning is now a quiet dismissible tip.
- 2026-12-03 12:44 PM CT: M8-backups-cloud.md updated: hard rule no cloud, no internet, no AI with tests; no synced-folder wording; network folders refused.
- 2026-12-03 6:08 PM CT: M8-fix-pr79-cloud.md: 12 fixes on PR 79 (portable fingerprint key, crash-safe swap journal, restore on a new computer, full compare, safe roll back, cleanup, header bounds, per-account trial balance, hardening, words, docs) plus a required domain-expert review. Mockup gained a "New computer" view.
- 2026-12-03 7:15 PM CT: M8-fix-pr79-cloud.md: added Fix 13 from the CPA review (restore that reopens a locked period needs a typed UNLOCK; history after the backup is kept); caps 240k / 85 turns. Mockup Restore 2 gained the UNLOCK field.
- 2026-12-04 6:25 AM CT: M8-fix2-pr79-cloud.md: round 2 on PR 79 after the re-review of head 21da410: a roll back that can't finish keeps the journal and old books, the journal marks the restore kept only after the history is written, the masker reloads the restored fingerprint key, and a server test for UNLOCK 409; caps 120k / 40 turns.
