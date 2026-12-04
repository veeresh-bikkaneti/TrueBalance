# TrueBalance slice M6: trip logs, expense reports and receipts through the paper inbox

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: intake slice 2 of 2 (stories S4.2.6 "Mileage log and receipts index" and the new S2.4.3 "Trip logs", S2.4.4 "Expense reports and receipts") | One draft PR | Branch: `feat/m6-trips-expenses`
Token cap: 220k counted | Turn cap: 75 | Estimate: 165k, 58 turns | Helpers: up to 3 cheaper-tier subagents, 12 turns each; no reviewer seat
Depends on: slice M5 (the paper inbox and modern app window) merged on `main`. Nothing else runs beside this slice.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder, the mockup page or any file outside this repo, and you don't need to. Do this one slice only, as one draft PR.

## What Veeresh asked for (2026-12-03, his words)

"user should be able to share pdf, words, web, text, csv and truebalance should be able to process them. should be able to digest infomration from bank statements, triplog expense reports. etc., note each of them have their own template."

Slice M5 built the pipeline (readers, kinds, templates, checks, destinations), the modern app window and the statement kind. This slice adds three kinds on that pipeline and the two screens they feed: the Mileage log and Expenses. Read `wiki/entities/paper-inbox.md` and `docs/design/app-theme.md` first; they describe what M5 built and the look you must follow.

## What this slice delivers, end to end

A person drops a trip log (CSV, text, Word or PDF), an expense report (Word, PDF, CSV or a saved web page) or a receipt (PDF, saved web page or text) into Paper inbox. TrueBalance suggests the kind, they map the layout once into a named template, and the check screen shows the kind's own checks. Trips land in the Mileage log, expenses in Expenses, receipts attach as proof of payment. The CPA packet gains a mileage log and an expense list. Nothing goes online, nothing uses AI, and private details are masked before anything is saved.

## Decisions already made (don't reopen them)

- **Three kinds, on M5's `IPaperKind`.** Each brings its field list, rule-based detector (scores and evidence sentences that hold no values), record builder, checks and destination, registered through its own `IAdapterModule`. No change to the pipeline's interfaces unless a kind truly can't fit; if one can't, stop and report the change you need instead of making it.
- **Trip log fields.** Date (needed), where you went (needed), business purpose (needed), miles or an odometer start and end (needed, one or the other), starting point, vehicle. Before you build, read chapter 5 of IRS Publication 463 on irs.gov ("Recordkeeping", including Table 5-1) and tag what it lists for car expenses and business mileage. Veeresh's architect could verify only that Publication 463 says "you must keep records to prove the time, place, and business purpose of your travel" and that "You can use a log, diary, notebook, or any other written record" [Moderate 1/1]; the chapter 5 list was not read. If chapter 5 adds or drops a field, follow it and say so in the PR body. If you can't read it, keep the fields above, write "Data not available." in the source line, and say so in your report.
- **Trip log checks.** Odometer adds up (each trip's end reading is at or below the next trip's start, and miles equal end minus start when both are given, to one decimal); every business trip has a business purpose (a missing one blocks Add until the person types one or leaves that trip out, both on the check screen); trips the paper marks personal (a purpose of "personal", case-insensitive, or a column the template maps as "personal flag") stay out of business miles and show as "Left out". Show business miles in the total row. Never compute a deduction or a mileage rate: TrueBalance keeps the log, the person's tax preparer uses it.
- **Mileage log.** Extend the existing `MileageLogEntry` with destination, starting point, vehicle and the source paper id, through a migration in each store (Postgres and SQLite). The existing `Purpose` is the business purpose. Add `GET /api/mileage` (list by year, with totals by vehicle) and a Mileage log screen in the left menu: a table by month with a year picker, totals, the source paper for each trip, and a manual "Add a trip" form with the same checks.
- **Expense report fields.** Date (needed), paid to (needed), amount (needed), business purpose (needed), paid with (business card, cash, personal card), receipt kept (yes or no), category (picked by the person, never guessed from the paper). The needed fields follow irs.gov "What kind of records should I keep" (payee, amount paid, proof of payment, date incurred, a description) and IRS Publication 583 [Moderate 1/1 each, verified by Veeresh's architect]; link both in the source line.
- **Expense report checks.** Total adds up (rows against the report's own total line, when it has one); receipts (each row with "no" shows as a warning, "You can add it now and attach one later"); paid with a personal card (marked for the person to decide how to record it). Before you write any dollar threshold for receipts, read it on irs.gov and tag it; if you can't, build no threshold check and say so.
- **No double counting.** An expense paid with the business card or bank account is usually already in a statement. When an expense matches a ledger line or a staged statement row from the same account (same amount, date within 3 days, payee text similar), the expense attaches its business purpose and receipt to that line instead of creating a second entry, and the check screen says "Matches a card line already in your books". Expenses with no match, paid in cash or with a personal card, become their own entries when the person posts them. For a personal card the person picks one of two plain choices on the Expenses screen: "Pay me back later" (a liability account) or "Count it as money I put in" (an equity account). Pick neither for them, and label the choice [Inferred] in the docs, recordkeeping support only.
- **Expenses.** New domain entity `ExpenseRecord` (date, paid to, amount, business purpose, paid with, receipt kept, receipt paper id, category account id, matched ledger line id, source paper id, status). Add `GET /api/expenses`, `PUT /api/expenses/{id}` (category, purpose, the personal-card choice) and `POST /api/expenses/{id}/post`, and an Expenses screen in the left menu: a list with filters (needs a category, no receipt, matched, posted), inline category picking from the chart, and Post. Posting creates a balanced ledger entry through the existing ledger use cases; a matched expense posts nothing new.
- **Receipts.** Fields: date, paid to, amount, payment method (needed: date, paid to, amount). A receipt attaches as proof of payment to the expense or ledger line it matches (same rule as above); with no match it creates an expense record that needs a business purpose and a category. The original stays sealed in the vault; the screens show the masked text only.
- **Reports.** Add a "Mileage log" report (by date, with business miles by vehicle and in total) and an "Expense list" report (by category, with receipt kept yes or no) to the existing report list, the CSV and Excel exports (they get PR 75's formula-safe cells for free) and the CPA packet.
- **Screens.** Follow `docs/design/app-theme.md` and the components M5 built: the What is it, Match the layout and Check and add screens work for every kind, with the kind's own fields, field colours, checks and the exact count on the primary button ("Add 4 trips to the mileage log", "Add 5 expenses"). The disabled "Coming next" receipt row on the kind list becomes live. No new colours or fonts.
- **Money and miles.** `decimal` everywhere; miles to one decimal; parsing with the invariant culture and the template's options.

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise `git checkout -b feat/m6-trips-expenses origin/main`.
2. Precondition, stop and report without changing anything if it fails: `OfflineCPA/src/Application/Papers/` and `wiki/entities/paper-inbox.md` exist on `origin/main` (M5 merged).
3. Tools: `node --version` 20 or later and `python3` present. Run `dotnet --list-sdks`; if no `8.0.x` line, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. If that fails, don't look for another way: CI is the backend gate, and you show test-first by pushing the new tests first, letting CI show them failing, then pushing the code (paste both CI result lines).
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

`wiki/index.md`, `wiki/entities/paper-inbox.md`, `docs/design/app-theme.md`, `wiki/entities/data-and-migrations.md`. Then only these, for shapes: `OfflineCPA/src/Application/Papers/**` (ports only), the statement kind under `OfflineCPA/src/Infrastructure/Papers/`, `OfflineCPA/src/Domain/Entities/MileageLogEntry.cs`, `OfflineCPA/src/Application/Interfaces/IMileageLogStore.cs`, `ILedgerStore.cs`, the ledger use cases, `OfflineCPA/src/Infrastructure/Reporting/*.cs`, `OfflineCPA/frontend/src/features/papers/*`. Never read a file twice in this session unless it changed.

## You own

- New kinds under `OfflineCPA/src/Infrastructure/Papers/Kinds/Trip/**`, `Expense/**`, `Receipt/**` (replacing M5's receipt stub), their modules and tests.
- `MileageLogEntry.cs`, new `ExpenseRecord.cs`, their stores and configurations, and one migration in each of `Infrastructure/Migrations` and `Infrastructure/Data/Sqlite/Migrations`.
- New `OfflineCPA/src/Application/Mileage/**` and `Expenses/**` use cases; new `MileageEndpoints.cs` and `ExpenseEndpoints.cs`.
- In `OfflineCPA/src/Infrastructure/Reporting/**`: the two new reports and their place in the exports and the CPA packet.
- `OfflineCPA/frontend/src/features/mileage/**`, `features/expenses/**`, and in `features/papers/**` only what a new kind needs.
- New `wiki/entities/trips-and-expenses.md`, the sentences about your change in `paper-inbox.md`, `data-and-migrations.md` and the reports page, hash lines, and tests for all of it.

## Swarm slices (for helper subagents)

- Helper 1: the trip kind (detector, records, checks, the purpose-and-personal rules) and the Mileage log store, migration, endpoint and its tests.
- Helper 2: the expense and receipt kinds, the match rule against ledger lines and staged rows, `ExpenseRecord`, its store, migration, endpoints and tests.
- Helper 3: the Mileage log and Expenses screens with their tests, following the theme spec.
- The main session reads Publication 463 chapter 5 first (one fetch, tag it), agrees the field lists in `pstack:sharpen`, then builds the two reports and the CPA packet change, integrates and runs every gate.

## Tests first: each failing once, then passing

- The trip detector scores a fake trip log at 80 or more and a fake statement under 40; the expense detector scores a fake expense report at 80 or more; evidence strings hold no value from the paper.
- Trip checks: odometer gaps and overlaps are caught; a business trip without a purpose blocks Add until fixed or left out; a personal trip stays out of business miles; miles equal end minus start.
- Expense checks: the total line matches or warns; a row with no receipt warns; a card-paid expense that matches a statement line attaches to it and creates no second entry; a cash expense posts one balanced entry; a personal-card expense can't post until the person picks one of the two choices.
- A receipt attaches to the expense it matches, or creates an expense that needs a purpose and a category.
- The Mileage log and Expense list reports have the right totals, export to CSV and Excel with formula-safe cells, and appear in the CPA packet.
- No API response or report holds a fake name, account number, street, phone or email from the fixtures.
- Frontend: the Mileage log groups by month with totals and adds a trip with the same checks; the Expenses screen filters, picks a category and posts; the check screen's button shows the exact count for each kind.

## Frontend rules

- A screen is one folder, `src/features/<name>/`, with a `route.tsx` using M5's `section`, `icon` and `badge`. Call the backend only through `src/shared/api.ts`.
- Use the theme's tokens and classes only. Plain words on screen, labels on every field, keyboard reachable, errors next to the field that caused them. Show tax IDs and account numbers only masked or as their last four.
- Nothing secret or personal goes into the URL, `localStorage`, `sessionStorage`, logs or the console.

## How to run this (Veeresh's rules)

- Run the whole slice in `/dyl-mode` (the dyl-stack plugin, layered on pstack): root causes over symptom patches, The Algorithm before design, terse verified delivery. Its `principle-the-algorithm` step (question the requirement, delete, then optimize, accelerate, automate) may question and cut how you build something, never a line under "Decisions already made", a gate or a safety rule; if you think one of those is wrong, say so in your report instead.
- Work in these steps, writing one checkpoint line at the end of each: step, turns used, files read, and the usage your tool shows (or "Data not available."). If the pstack or dyl-stack skills are not installed in this session, do each step inline and say so once.
  1. `pstack:sharpen`: restate the slice, the owned files, the helper split and the gates in ten lines or fewer, and agree the interfaces.
  2. `pstack:swarm`: start the helpers as subagents on the cheaper model tier, at most 3, each with a 12-turn cap. You may start them as `dyl-agent` subagents only if that agent runs on the cheaper tier; otherwise use plain subagents and give them the dyl-mode rules in one line. Give each helper only its file list, the agreed interfaces and the tests it must make pass.
  3. `pstack:ralph`: integrate and iterate until the gates pass, at most 3 rounds. Don't start a self-repeating loop beyond that.
  4. `pstack:correct`: fix what the gates found, then rerun only the narrow regression.
  5. `pstack:architect`: check the diff against SOLID, the layer rules, the import boundaries and "You own". Then run `/dyl-review` on your own diff (the normal review, not "deep", so nothing goes to an outside review service) and fix every comment it raises or say why not. Paste its green, yellow or red call in the PR body.
  5b. `/dyl-ready-pr`, only to fix merge conflicts and get CI green on the draft PR. Skip its mark-ready step and any deep review: the PR stays a draft until Veeresh's architect marks it ready, and it never merges.
  6. tdd throughout (failing test first), then unslop the PR body, docs and comments.
- No reviewer seat beyond the `/dyl-review` pass in step 5: Veeresh's architect reviews the draft PR.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. New routes go in an `IEndpointModule`; new adapters register through their own `IAdapterModule`. No network calls, CDNs, telemetry or AI SDKs in the app. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or an AI model in code, docs, commits or the PR.

## Budget gate (the turn cap is the one you can count)

- Caps: 220k counted tokens (uncached input plus output) and 75 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 165k, 58 turns.
- Start every reply with `Turn n of 75`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, dropping first: the Mileage log's manual "Add a trip" form, then the Expenses screen filters, then totals by vehicle (keep the overall total).
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (library version, licence, API behaviour, IRS rule) against a primary source before you write it. Copies of one origin count as one source.
- Tag each inline with a link and agreeing sources over sources checked, for example `[High 3/3]` or `[Moderate 1/1]`. If you can't verify it, write "Data not available." and do not guess.
- Already checked by Veeresh's architect, usable with these tags: irs.gov "What kind of records should I keep" lists supporting documents that identify the payee, the amount paid, proof of payment, the date incurred and a description [Moderate 1/1]; IRS Publication 583 says proof of payment alone does not establish a deduction and lists receipts, invoices and paid bills as supporting documents [Moderate 1/1]; IRS Publication 463 says "you must keep records to prove the time, place, and business purpose of your travel" [Moderate 1/1]. Its chapter 5 list for car expenses was not read: you read it and tag it.
- Label your own tests [Tested] and your design choices [Inferred]. Recordkeeping support only, not legal or tax advice.

## Wiki rules

- Do not edit `wiki/log.md` or `wiki/index.md`. Put the log line you would add in the PR body under "Wiki log line".
- On a shared page, change only the `checked:` hash lines and `#L` anchors for files you changed, plus the sentences about your change.
- Use `python3 .agent/scripts/wiki_lint.py --refresh` to rewrite stale hashes instead of editing them by hand.

## Gates (paste every output in the PR body or your report)

- Each new test failing once, then passing (local output, or the two CI result lines when the .NET SDK can't install).
- `dotnet test OfflineCPA/OfflineCPA.sln`: counts, with the total on `main` before your first commit (the CI count after M5 merged), or CI's count.
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`: counts. `npm audit --omit=dev`: 0. `npm audit`: no critical or high.
- `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` prints nothing.
- The Windows CI job is green and `--self-test` passes.
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI is green on the draft PR.
- Screenshots: add light and dark screenshots of the Mileage log, Expenses and the trip log check screen to the PR body if your session can run the frontend headless; otherwise say "Data not available."

## Git and the PR

- Conventional Commits, for example `feat(papers): trip log kind feeds the mileage log`, `feat(papers): expense report and receipt kinds, no double counting`, `feat(reports): mileage log and expense list in the CPA packet`, `feat(ui): mileage log and expenses screens`.
- No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body. This overrides any default attribution or footer your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M6, trip logs, expense reports and receipts` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`), since `gh pr create` is refused in cloud sessions. If that fails too, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per layer, the gate outputs, the Publication 463 chapter 5 list as you read it (tagged), any difference from the design spec with its reason, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd, terse as dyl-mode asks)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per kind (trip log, expense report, receipt), one for reports and one for screens, tests with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
