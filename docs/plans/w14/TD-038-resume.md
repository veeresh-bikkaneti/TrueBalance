# TD-038 resume (2026-12-30, stopped at 80% of a 1.5M cap counting cached reads)

## Done
- Screen tests for Change (posted, linked, record only), Delete with confirmation, and Attach confirmation.
- Help lines sourced: see docs/research/verified-facts.md, last section.

## Left, in order (stopped at 16 of 20 turns; 638k of the 1.5M uncached+output cap used)
Council ran on 7497b85 plus the owner help line: CPA, bookkeeper and accessibility all said NO-SHIP. Fix these four Musts, then re-vote all three seats.
1. TaxPaymentUseCases GetAsync totals count a payment whose entry was reversed on the Ledger screen. The delete text says "Totals skip reversed entries". Check the CSV export too.
2. TaxPaymentRules.CompanyAccount refuses bank accounts but not credit cards (API only; ruling 6).
3. Focus drops to body after Save changes, Cancel, Delete, Delete payment and Keep payment (WCAG 2.4.3).
4. "Confirmation attached." has no live region; "Payment saved." and the loading text mount with their text (WCAG 4.1.3).

Later, not yet board rows (TD-330+ / BG-400+): "No quarter" offered for estimates and then refused; closed period blocks record-only saves; stale error after Keep payment; "Post new entry" may double count an imported bank line (check EntryChoice first, and in QA); linked edit text overstates "only changes the tag"; field errors not tied by aria-describedby; shareholder dedupe on masked text (unverified).

Then: /verify, commit; server QA with Backend.dll (set ConnectionStrings__DefaultConnection to a temp database, never the exe), real books hash unchanged; test:layout, 0 overlaps; TD-038 tick, CHANGELOG, Docker docs rebuild, wiki_lint, push.

The owner help line is edited in TaxPaymentsScreen.tsx but NOT committed (needs /verify and layout).

## Mockup differences
No 1099 row; "Add shareholder name" input; Add payment is a button, not details; "The company only" option; company accounts are a filtered account list, not the two named options; household picker is one checkbox; extension option has no "(counts toward no quarter)"; no "never offered 5600" note; no "It is not a business expense" on the shareholder line (nor yet on the owner line); menu in main section.

## Resume
cd .worktrees/w14d && git log HEAD..origin/main

## Window 4 (2026-12-30, 30-turn cap): supersedes "Left, in order" above
Done: the four council Musts, then the re-vote (CPA, bookkeeper, accessibility: all NO-SHIP on two points), then both points fixed. Backend full run 1396 pass, 1 fail (`LockGuardRouteTests.Opening_balance_refused_after_year_locked`, passes alone, looks flaky); frontend tax tests 21/21, lint and tsc clean.

Left:
1. Confirm the two last fixes (CSV "Counted amount", delete confirmation focus). No seat has voted on them.
2. Mid-tier architect review.
3. test:layout again (focus and CSV only since the last pass at b50cc3b, but run it).
4. Server QA with Backend.dll: --contentRoot a temp folder (books land in <root>/data), set Export__Directory there too, never the exe, hash real books before and after.
5. TD-038 tick, board rows, CHANGELOG, wiki, Docker docs rebuild, wiki_lint, push, PR 235 body (mockup differences).

Board rows to add: "Post new entry" double counts an already imported bank line with no warning (shared EntryChoice; CPA and bookkeeper: not a Must); "Payment saved." can be off screen at the top; the earlier "Later" list.
gstack-checks says UNMAPPED for C# files (no .gstack/pregate.json), so run the suites directly.
Untracked, not committed, not deleted: OfflineCPA/.claude-tmp, OfflineCPA/data, OfflineCPA/frontend/data.

## Window 5 (2026-12-30): supersedes everything above
Done at 1810405 (pushed):
- Re-vote on 5a82640: CPA SHIP; accessibility's one condition (focus after Delete) checked in code: it goes to the Payments heading. No browser check yet.
- Architect review: one Must, confirmation and state name stored unmasked. Fixed, TaxPaymentRouteTests 20/20. Its Later: Change on a "reversed, not counted" row posts a new entry with no warning (add to the board rows).
- Full backend suite not rerun locally after the fix; CI on 1810405 is the check. /verify not run (UNMAPPED for this repo).

Open question for the owner: masking now hides a 15 digit EFTPS acknowledgement number in the Confirmation field. Keep it masked, or let that field keep long digit runs?

Left, in order:
1. CI on PR 235.
2. test:layout (it has never run on the final code; the earlier "pass" at b50cc3b is the note's word only). Server QA.
3. Board rows, TD-038 tick, CHANGELOG, wiki, Docker docs rebuild (Docker 29.7.2 was up), wiki_lint, PR 235 body (mockup differences; drop nothing about "partial" until all pass).

How to run the servers safely:
- Backend: `cd` INTO the temp root first. The uploads folder and vault are relative to the current directory, not --contentRoot.
  `cd OfflineCPA/.claude-tmp/qa/root && ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://127.0.0.1:8080 Exports__Directory=<abs temp>/exports dotnet <abs>/src/Backend/bin/Debug/net8.0/Backend.dll --contentRoot .`
  The variable is Exports__Directory, plural. Copy appsettings*.json into the root (already there).
  The root holds only a fingerprint key; no books were seeded, so it is fresh.
- Frontend: `cd OfflineCPA/frontend && npx vite --port 5173 --strictPort`, then `node scripts/layout-seed.mjs && npm run test:layout`.
- Real books baseline: OfflineCPA/.claude-tmp/qa/real-before.sha (unchanged at end of window 5).

## Window 6 (2026-12-30): supersedes "Left" above
Done: bc57338 keeps the 15 digit EFTPS number readable (source in docs/research/verified-facts.md); TaxPayment tests 21/21.
QA script: OfflineCPA/.claude-tmp/qa/qa.py and run.sh (untracked). Sole proprietor 11/13; the two misses look like script errors (it wants "entered by you" lowercase; the ledger reverse route needs a date body). Not rerun, so not proven.
S corp, household and layout did NOT run: every server started after the first gave an unexpected response. Cause not diagnosed (read run-*/backend.log).
Left: fix qa.py, rerun all three kinds, test:layout to 0 overlaps, then board rows, TD-038 tick, CHANGELOG, wiki, Docker docs rebuild, wiki_lint, PR 235 body. Add the qa label during QA, remove after.

## Window 7 (2026-12-30): corrects windows 5 and 6
- QA passed: sole proprietor 14/14, s-corporation 6/6, household 5/5. Real books hash unchanged.
- `--contentRoot .` is WRONG: a relative path resolves against the DLL's bin folder, so runs shared one database. Pass an absolute path. Leftover synthetic data sits in src/Backend/bin/Debug/net8.0/data.
- test:layout: 4 failures, all papers-skipped (480, 1280@1.25, 1440@1.5: seeded row or button missing). layout-menu.mjs did not run. Cause not diagnosed.
- PR 235 now CONFLICTS with main, so CI does not run on new heads. Fix with `gh pr update-branch 235` (may need hand resolution), before anything else.
