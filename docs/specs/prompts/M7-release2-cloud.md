# TrueBalance slice M7: Release 2, ledger cleanups, the network list in Settings, the 1099 vendor summary

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: Release 2, three stories (S1.4.1 "Ledger cleanups: lock time, one event list", S3.6.1 "See every network attempt in Settings", S4.2.5 "1099 vendor summary") | One draft PR | Branch: `feat/m7-release2`
Token cap: 200k counted | Turn cap: 70 | Estimate: 150k, 52 turns | Helpers: up to 3 cheaper-tier subagents, 12 turns each; no reviewer seat
Depends on: slice M6 (PR 77, trips and expenses) merged on `main` at `ea6b191` or later. Nothing else runs beside this slice.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder, the mockup page or any file outside this repo, and you don't need to. Do this one slice only, as one draft PR.

## What this slice delivers, end to end

1. **Ledger cleanups.** A locked period records when it was locked. The ledger has one list of event types instead of two. The domain event dispatcher is injected, not created with `new` inside use cases.
2. **Network list.** A new Settings section shows every attempt the app made to reach the network: when, what tried, where to (host only) and whether it was blocked or allowed. Read-only. Today the gate writes these to the ledger audit log, but nothing shows them.
3. **1099 vendor summary.** For a tax year, TrueBalance adds up what the business paid each vendor from its posted books, shows who is at or over the year's 1099 limit, and keeps tax IDs masked. The person links payments to vendors in three places: the Sort and post screen, the Expenses screen, and a "Link payments" list on the Vendors screen.

Nothing goes online, nothing uses AI, private details stay masked, and nothing here computes tax or files a form. TrueBalance keeps the record; the person's tax preparer uses it.

## Decisions already made (don't reopen them)

### S1.4.1 ledger cleanups

- **One event list.** `LedgerAction` (enum: DraftCreated=0, Posted=1, Reversed=2, PeriodLocked=3, NetworkGateDenied=4, NetworkGateGranted=5) and `LedgerEventType` (string constants EntryDrafted, EntryPosted, EntryReversed, PeriodLocked, NetworkGateDenied, NetworkGateGranted) say the same thing twice. Keep the enum as the single list, delete `LedgerEventType`, and derive any string that is stored or shown from one mapping next to the enum. Stored values must not change: existing audit rows keep reading the same. Pin every int and every string with a test before you delete anything. Add `VendorPaymentLinked=6` and `VendorPaymentUnlinked=7` for S4.2.5.
- **Inject the dispatcher.** `DomainEventDispatcher` is created with `new` in CreateDraftEntry, PostEntry, ReverseEntry and LockPeriod. Put it behind an `IDomainEventDispatcher` in Application, register it once, and inject it. No behaviour change; the existing tests stay green unchanged except for construction.
- **Lock time.** Add `Period.LockedAtUtc` (nullable). Locking sets it from the app's clock abstraction, never `DateTime.UtcNow` directly. Periods locked before this change keep null and show "Lock time not recorded" wherever a lock time is shown. Unlocking (if the code allows it) clears it.
- **Audit stays append-only.** `LedgerAuditRecords` and its `TR_LedgerAuditRecords_AppendOnly` trigger are untouched.

### S3.6.1 network list in Settings

- **Read route.** `GET /api/network/attempts?take=200` (default 200, at most 1000), newest first, from the audit records with action NetworkGateDenied or NetworkGateGranted. Each item: time (UTC), what tried (the sanitized adapter name already stored), where to (the sanitized host already stored, never a path, query or full URL), result (blocked or allowed). Also return counts: blocked, allowed. Add it through an `IEndpointModule`. Read through a small Application query over the existing store; no new table.
- **Nothing new is stored.** If you find any attempt record that holds more than adapter name and host, don't widen the route to show it; strip it in the route and report it.
- **Settings section.** A new `src/features/settings/` folder with a "Settings" entry in the rail's Setup section (after Lock and privacy) and a Network tab. Page text: "Everything TrueBalance does stays on this computer. If anything ever tries to reach the internet, it is stopped and listed here." The table has When (local time), What tried, Where to (monospace), Result (a pill: Blocked or Allowed). A side panel shows "Network switch: Off" while no integration is on, "Integrations on: None", and the two counts, with the note "Only the name of what tried and the host are kept. No file, name or number from your books is ever in this list." Empty state: "Nothing has tried to go online. TrueBalance works fully offline." An About tab may show the app version only; skip it if it costs more than two turns.

### S4.2.5 1099 vendor summary

- **Link table, because posted entries are immutable.** A new entity `VendorPayment` (Id, VendorId, LedgerEntryId, PaidBy, LinkedAtUtc) in its own table, unique on `LedgerEntryId` (one entry pays one vendor). The person can link and unlink; each link or unlink writes an audit record (`VendorPaymentLinked` or `VendorPaymentUnlinked`) holding ids only. Posted entries and their postings are never edited.
- **PaidBy** is Bank or cash, Card, or Not known. Default it from the source when there is one: an entry posted from an `ExpenseRecord` with `PaidWith` BusinessCard or PersonalCard is Card, Cash is Bank or cash. Otherwise Not known, and the person can change it in the link list. Never guess it from an account's name.
- **Amount paid** for a linked entry is the sum of its debit postings. An entry that was reversed, and the reversing entry itself, count zero and show as "Reversed" in the link list. The tax year is the entry's date.
- **Limit from data, never hard-coded.** Read the year's limit through `JsonTaxMapCatalog.Form1099Threshold(taxYear)` (today `tax-maps/years/2026.json` has `"form1099Threshold": 2000` and sources `https://www.irs.gov/pub/irs-pdf/i1099mec.pdf`). A year with no limit in its data file shows "No 1099 limit in the tax-year data for this year" and no "Needs a 1099" pills.
- **Verify before you count cards out.** Read the current Instructions for Forms 1099-MISC and 1099-NEC (the i1099mec link above) on irs.gov and tag what you find. (a) Does the limit in the data file match the instructions for 2026? If not, stop the 1099 part, report the mismatch, and change nothing in the data file. (b) Do the instructions say payments made with a credit card or payment card are not reported on Form 1099-NEC? Veeresh's architect did not verify this. If you verify it, card payments show in a "Paid by card" column and are not counted toward the limit, with the note "Card payments are shown but not counted: the card company reports those." If you can't verify it, write "Data not available." in the source line, count every payment, and show the card column for information only, with the note "How card payments are treated was not confirmed; all payments are counted."
- **Not known counts.** Payments with PaidBy Not known count toward the total and the row shows "Some payments don't say how they were paid". Over-counting asks the preparer to check; under-counting hides a form.
- **Summary.** `GET /api/vendors/1099?year=2026` returns, per vendor with at least one linked payment in the year: vendor name (masked as today), tax ID kind and last four only (or "Missing"), paid and counted, paid by card, not-known flag, and the status: "Needs a 1099" (counted at or over the limit), "Under the limit", or "Card only". At exactly the limit, the vendor needs a 1099. Also return the limit and its source link. Vendors not marked `Issue1099` still show, with "Not marked for 1099" in place of the status, so the person can see and fix it.
- **Suggestions.** `GET /api/vendors/{id}/payment-suggestions?year=2026` lists posted, unlinked, unreversed entries in that year whose description is similar to the vendor's name (normalized, whole-word overlap; no fuzzy library needed). Masked text compares to masked text. Suggestions are never linked until the person ticks them. `POST /api/vendors/{id}/payments` links a list of entry ids with their PaidBy; `DELETE /api/vendors/{id}/payments/{entryId}` unlinks.
- **Where the person links.**
  - Vendors screen: a "1099 summary" tab beside the existing list, a year picker, the table, a side panel "How this is counted" (the limit, "Your tax-year data file, with its IRS link", the card note from above, "Missing tax ID: add it on the List tab before you file"), and "Link payments", which opens the suggestions for the selected vendor with checkboxes, date, payee text, amount, paid from, and "Link n payments" with the exact count.
  - Sort and post: a "Vendor (for 1099)" picker on each money-out row, default None. It is suggested only when the row's payee matches a vendor name by the same rule; the person keeps or changes it. Money-in rows show "Money in, no vendor". Posting creates the link in the same unit of work as the entry.
  - Expenses screen: the same picker on each expense row; posting a linked expense creates the link with PaidBy from `PaidWith`. A matched expense (it posted nothing new) links the matched ledger entry instead.
- **Reports.** Add a "1099 vendor summary" report (by year, same columns, tax IDs as last four only) to the report list, the CSV and Excel exports (formula-safe cells) and the CPA packet.
- **Never** show a full tax ID, decrypt `EncryptedTaxId`, compute withholding, or file anything.

### One migration per store

`Period.LockedAtUtc` and the `VendorPayments` table go in one migration named `Release2` in each store (Postgres and SQLite). Check the SQLite one applies to an encrypted database in a test; check the Postgres one at least as a generated script.

## Screens (Veeresh approved these from a mockup; build to this description)

The mockup's window frame is illustrative. Build only the page content and the rail entry, with the theme in `docs/design/app-theme.md` (bundled Geist, Geist Mono and Fraunces, existing tokens and components; no new colours or fonts).

- **Settings › Network:** heading "Settings", the page text above, tabs Network and About, the table, the side panel and the empty state, as described under S3.6.1.
- **Vendors › 1099 summary:** heading "Vendors", text "Contractors you may need to send a 1099. TrueBalance adds up what you paid each one this year from your posted books.", a segmented year picker, tabs List and 1099 summary, a table with Vendor, Tax ID (for example `EIN ••-•••4821`, or "Missing"), Paid in 2026 (right aligned), Paid by card (right aligned), 1099 (a pill: "Needs a 1099" in the warning style, "Under the limit" or "Card only" plain; a card-only row is dimmed). The side panel and the Link payments panel as described under S4.2.5, with Cancel and "Link n payments".
- **Sort and post:** the existing table gains a "Vendor (for 1099)" column with a labelled picker, and the page text gains "If a line paid a contractor, pick the vendor too, so the 1099 summary counts it."

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise `git checkout -b feat/m7-release2 origin/main`.
2. Precondition, stop and report without changing anything if it fails: `OfflineCPA/src/Domain/Entities/ExpenseRecord.cs` and `wiki/entities/trips-and-expenses.md` exist on `origin/main` (M6 merged).
3. Tools: `node --version` 20 or later and `python3` present. Run `dotnet --list-sdks`; if no `8.0.x` line, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. If that fails, don't look for another way: CI is the backend gate, and you show test-first by pushing the new tests first, letting CI show them failing, then pushing the code (paste both CI result lines).
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

`wiki/index.md`, `wiki/entities/ledger.md`, `wiki/entities/data-and-migrations.md`, `docs/design/app-theme.md`, and the wiki pages that describe the network gate and vendors (find them through `wiki/index.md`). Then only these, for shapes: `OfflineCPA/src/Domain/Entities/Period.cs`, `LedgerAuditRecord*`, `Vendor.cs`, `ExpenseRecord.cs`; `LedgerAction` and `LedgerEventType`; `DomainEventDispatcher` and the four use cases that create it; `LocalNetworkGate`, `ScopedNetworkAttemptLog`, `LedgerNetworkAttemptLog`; `JsonTaxMapCatalog`; the vendor endpoints; `OfflineCPA/src/Infrastructure/Reporting/*.cs`; `OfflineCPA/frontend/src/features/vendors/*`, `features/expenses/*` and the Sort and post screen's folder. Never read a file twice in this session unless it changed.

## You own

- The ledger event enum and its mapping, `IDomainEventDispatcher` and its registration, the four use cases' constructors, `Period.cs` and its configuration.
- New `VendorPayment.cs`, its store and configuration, and one `Release2` migration in each of `Infrastructure/Migrations` and `Infrastructure/Data/Sqlite/Migrations`.
- New Application queries and use cases under `OfflineCPA/src/Application/Network/**` and `Application/Vendors/**` (or the existing vendors folder), new `NetworkEndpoints.cs`, and the 1099 routes in the vendor endpoint module.
- The Sort and post and Expenses posting paths, only for creating the link.
- In `OfflineCPA/src/Infrastructure/Reporting/**`: the new report and its place in the exports and the CPA packet.
- `OfflineCPA/frontend/src/features/settings/**` (new), and in `features/vendors/**`, `features/expenses/**` and the Sort and post folder only what the vendor picker and the 1099 tab need.
- The sentences about your change in `wiki/entities/ledger.md`, the vendors page, the network gate page and `data-and-migrations.md`, hash lines, and tests for all of it.

## Swarm slices (for helper subagents)

- Helper 1: S1.4.1 end to end (enum pinning tests, one list, injected dispatcher, lock time) and the `Release2` migrations once Helper 2's entity is agreed.
- Helper 2: S4.2.5 backend (the entity, store, link and unlink with audit, summary, suggestions, posting links from Sort and post and Expenses, the report).
- Helper 3: the screens (Settings › Network, the Vendors 1099 tab and Link payments, the vendor picker on Sort and post and Expenses) with their tests.
- The main session reads i1099mec first (one fetch, tag it), agrees the interfaces in `pstack:sharpen`, builds the network read route, integrates and runs every gate.

## Tests first: each failing once, then passing

- Every `LedgerAction` int and its string are pinned, and an audit row written before the change still reads the same.
- Locking a period records the clock's time; a period locked before the change reads as "Lock time not recorded".
- The four use cases get the dispatcher by injection (construction test), and events still dispatch.
- The network route returns blocked and allowed attempts newest first with host only, caps `take` at 1000, and returns counts; an empty log returns the empty list.
- 1099: a vendor counted at $1,999.99 is "Under the limit" and one at exactly $2,000.00 "Needs a 1099" (using the 2026 data file); a reversed entry counts zero; card payments follow what you verified (out with the note, or counted with the note); a Not known payment counts and flags the row; a year with no limit shows no pills; one entry can't link to two vendors; link and unlink each write one audit record with ids only.
- Posting a Sort and post row or an expense with a vendor creates the link in the same unit of work; a matched expense links the matched entry.
- No API response, report or export holds a full tax ID or a fake name, account number, street, phone or email from the fixtures.
- Frontend: the Network tab shows rows and the empty state; the 1099 tab shows the pills and the exact count on "Link n payments"; the Sort and post picker defaults to None and offers a suggestion only on a name match; money-in rows have no picker.

## Frontend rules

- A screen is one folder, `src/features/<name>/`, with a `route.tsx` using the existing `section`, `icon` and `badge`. Call the backend only through `src/shared/api.ts`.
- Use the theme's tokens and classes only. Plain words on screen, labels on every field, keyboard reachable, errors next to the field that caused them. Show tax IDs only masked or as their last four.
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
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. New routes go in an `IEndpointModule`; new adapters register through their own `IAdapterModule`. No network calls, CDNs, telemetry or AI SDKs in the app. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or an AI model in code, docs, commits or the PR. Never pre-fill a real bank or vendor name anywhere.

## Budget gate (the turn cap is the one you can count)

- Caps: 200k counted tokens (uncached input plus output) and 70 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 150k, 52 turns.
- Start every reply with `Turn n of 70`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, dropping first: the Settings About tab, then the vendor picker on the Expenses screen (keep Sort and post and the Link payments list), then the 1099 report in the CPA packet (keep the screen and the CSV).
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (library version, licence, API behaviour, IRS rule) against a primary source before you write it. Copies of one origin count as one source.
- Tag each inline with a link and agreeing sources over sources checked, for example `[High 3/3]` or `[Moderate 1/1]`. If you can't verify it, write "Data not available." and do not guess.
- Not verified by Veeresh's architect: the 2026 limit and the card-payment rule in i1099mec. You read them and tag them.
- Label your own tests [Tested] and your design choices [Inferred]. Recordkeeping support only, not legal or tax advice.

## Wiki rules

- Do not edit `wiki/log.md` or `wiki/index.md`. Put the log line you would add in the PR body under "Wiki log line".
- On a shared page, change only the `checked:` hash lines and `#L` anchors for files you changed, plus the sentences about your change.
- Use `python3 .agent/scripts/wiki_lint.py --refresh` to rewrite stale hashes instead of editing them by hand.

## Gates (paste every output in the PR body or your report)

- Each new test failing once, then passing (local output, or the two CI result lines when the .NET SDK can't install).
- `dotnet test OfflineCPA/OfflineCPA.sln`: counts, with the total on `main` before your first commit, or CI's count. 0 failed.
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`: counts. `npm audit --omit=dev`: 0. `npm audit`: no critical or high.
- `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` prints nothing.
- The Windows CI job is green and `--self-test` passes.
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI is green on the draft PR.
- Screenshots: add light and dark screenshots of Settings › Network, the Vendors 1099 tab and the Sort and post picker to the PR body if your session can run the frontend headless; otherwise say "Data not available."

## Git and the PR

- Conventional Commits, for example `refactor(ledger): one event list, injected dispatcher, lock time`, `feat(network): list every network attempt in Settings`, `feat(vendors): link payments and the 1099 vendor summary`, `feat(ui): settings network tab, 1099 tab and vendor pickers`.
- No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body. This overrides any default attribution or footer your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M7, Release 2 (ledger cleanups, network list, 1099 vendor summary)` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`), since `gh pr create` is refused in cloud sessions. If that fails too, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per layer, the gate outputs, what you read in i1099mec (tagged), any difference from this prompt with its reason, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd, terse as dyl-mode asks)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per story (ledger cleanups, network list, 1099 summary), one for screens, one for what i1099mec said about the limit and card payments, tests with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. Not tax advice.

Last line, always:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any figure you can't read, and say in one line why. Turns are always available from your `Turn n of 70` lines.
