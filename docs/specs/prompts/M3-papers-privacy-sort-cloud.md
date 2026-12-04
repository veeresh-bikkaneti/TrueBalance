# TrueBalance slice M3: bring in your papers, check them for privacy, sort and post

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: MVP slice 3 of 4 (stories S2.2.1 + S2.2.2) | One draft PR | Branch: `feat/m3-papers-privacy-sort`
Token cap: 160k counted | Turn cap: 55 | Estimate: 115k, 42 turns | Helpers: up to 3 cheaper-tier subagents, 10 turns each; no reviewer seat
Depends on: slice M1 (PR 67) on `main`. Runs beside M2, which owns other folders. No database change. Unblocks: M4 (the Windows app), reconcile and the report screens.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder or any file outside this repo, and you don't need to. Do this one slice only, as one draft PR.

## The MVP decision (Veeresh, 2026-11-28)

TrueBalance's first release is one Windows app. `TrueBalance.exe` starts the ASP.NET backend on `127.0.0.1` and shows the React screens in its own window (WebView2), not a browser tab. Nothing runs on the internet, there is no AI, and closing the window stops the server. Docker and a browser-only version come later and reuse the same core and screens, so nothing you build may assume one of them. Personal details never show in full on screen: the UI gets masked text, kinds and last fours only.

Already on `main` (slice M1, PR 67): the ledger theme (`src/shared/theme.css`, described in `docs/design/ledger-theme.md`), the six-step path in the shell, the local server lock (loopback only, Host check, per-launch token sent by `src/shared/api.ts`, Origin check, no CORS, security headers) and step 1, set up books. Reuse all of it. Don't restyle the shell or loosen the lock.

## What this slice delivers, end to end

Step 3 lets a user pick the folder where their statements, W-2s and W-9s are. Step 4 runs the privacy check on what they picked and shows, as it happens, each personal detail being found and hidden, then asks them to look it over. Step 5 lets them pick a category for each masked row and post it as a balanced entry. One new backend route, three screens and tests, in one PR.

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise run `git checkout -b feat/m3-papers-privacy-sort origin/main`.
2. Check the precondition, and stop and report without changing anything if it fails: `OfflineCPA/src/Application/Charts/GetBookSettings.cs` and `OfflineCPA/frontend/src/shared/theme.css` exist on `origin/main` (slice M1 merged).
3. Tools: `node --version` 20 or later and `python3` present. `dotnet --version` should be 8.x. If it's missing, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. In earlier cloud sessions this download failed (exit 56). If it fails, don't look for another way: CI is then the backend gate, and you show test-first for the backend by pushing a commit with the new tests first, letting CI show them failing, then pushing the code (paste both CI result lines).
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

The wiki is the map, so read it instead of re-reading the code: `wiki/index.md`, `wiki/entities/uploads.md`, `wiki/entities/pii-masking.md`, `wiki/entities/statement-import.md`, `wiki/entities/frontend-shell.md`, `wiki/entities/local-server-lock.md`, `docs/design/ledger-theme.md`. Then only these, for shapes: `OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs`, `OfflineCPA/src/Backend/Endpoints/ImportEndpoints.cs`, `OfflineCPA/src/Application/Interfaces/IPiiMasker.cs`, `OfflineCPA/src/Application/Interfaces/IDocumentVault.cs`. Never read a file twice in this session unless it changed.

## You own

- Backend: new `OfflineCPA/src/Backend/Endpoints/PrivacyEndpoints.cs` (its own `IEndpointModule`) and new `OfflineCPA/src/Application/Privacy/**`.
- Frontend: new `OfflineCPA/frontend/src/features/intake/**` (steps 3 and 4) and new `OfflineCPA/frontend/src/features/imports/**` (step 5).
- Tests for all of these, a new wiki page `wiki/entities/privacy-check.md`, the screen sentences in `wiki/entities/statement-import.md`, and the hash lines of files you changed.
- Don't touch `UploadEndpoints.cs`, `ImportEndpoints.cs`, the masker's rules, the vault, the database, `Program.cs`, `src/shared/**` or `src/shell/**`, `features/vault` or `features/vendors` (slice M2 owns those two), `uploads.md` or `pii-masking.md` beyond hash lines.

## Change

### Part A: step 3, choose a folder (story S2.2.1)

1. **Pick.** `features/intake` gives step 3 (`step: 3`, label "Choose a folder"). The user picks a folder with the folder picker (`showDirectoryPicker`, read mode). If it isn't available or fails, they pick files instead with `<input type="file" multiple>`, as in the "files" state below. Verify whether `showDirectoryPicker` works in WebView2 on a primary source and tag it, or write "Data not available."; the fallback must work either way.
2. **List.** Show each file with a tick and its type. Types TrueBalance can't read (anything but CSV, OFX, QFX and PDF) are shown as skipped and never sent. TrueBalance never writes, moves or deletes anything in the folder. File names stay on the screen only: never in a URL, a log or storage.
3. **Bring in.** "Run the privacy check on N files" sends each ticked file to the existing `POST /api/upload`, one at a time, and keeps the returned ids in memory. A failed file shows its error next to it and the others still go. The upload route refuses while the books are locked; show its message with a link to step 2, using the shell's own step navigation.

### Part B: step 4, the privacy check (story S2.2.1)

4. **Summary route.** `GET /api/privacy/checks?uploads=<id>,<id>` returns, per upload id and in total, how many of each kind were found and masked (tax IDs, account numbers, addresses, phone numbers, emails), and a short preview per file built only from masked text: each found item as its kind, its last four where the kind has digits, and its token. It never returns a raw value or the stored file name. Build it in `Application/Privacy/` from `IPiiMasker.MaskDetailed` over the stored upload's text, opened through `IDocumentVault` and the existing statement and PDF parsers. If the vault can open a file only by id and extension, try the allowed extensions; add no table. A locked vault gets the existing locked error.
5. **Screen.** Step 4 (`step: 4`, label "Privacy check") plays the four phases in the spec (Read, Find, Mask, You check) over the preview: a scan line, amber "found" labels on the partly hidden values, a strike, then the tokens, while the found and masked tally counts up from the summary. "Skip to the result" jumps to the end, "Watch again" replays, and with `prefers-reduced-motion: reduce` it shows the result at once. "Next: sort and post" stays disabled until the user ticks "I looked over what was found and hidden". "Something was missed? Hide it yourself" is shown but disabled, with a plain note that it comes later.

### Part C: step 5, sort and post (story S2.2.2, frontend only: every route exists)

6. **Batches.** `features/imports` is step 5 (`step: 5`, label "Sort and post"). It lists the staged batches (`GET /api/imports`) and opens one.
7. **Columns.** For a CSV with no saved layout, show the column-layout box from the spec: map date, description, amount (or debit and credit) and the bank's sign, preview it with the layout-preview route, and save the profile (`PUT /api/imports/profiles`) only after the preview succeeds. A failed preview saves nothing.
8. **Sort.** List the staged rows: date, masked description, category, amount, running balance, duplicate flag, and a total row. Each row gets a category picker (accounts from `GET /api/ledger/balances`) and "Post". Posting a flagged duplicate needs a second, explicit "Post anyway" tick.
9. **Discard.** A batch with nothing posted can be discarded after a confirm; the button is hidden once any row is posted.
10. **Errors.** Show the server's `error` text next to the action that failed; a locked vault links to step 2.

## Swarm slices (for helper subagents)

- Helper 1: Part B backend: `Application/Privacy`, `PrivacyEndpoints`, and their tests.
- Helper 2: Part C: `features/imports/**` and its tests.
- Helper 3: Part A: `features/intake/folder/**` (pick, list, bring in) and its tests.
- The main session builds step 4's screen (`features/intake/privacy/**`) once Helper 1's JSON is agreed, owns `features/intake/api.ts` and `features/imports/api.ts`, integrates and runs every gate.
- In `pstack:sharpen`, agree and write down: the summary JSON body, the two feature `api.ts` files, and how step 3 hands the upload ids to step 4 (in memory, never the URL).

## Tests first: each failing once, then passing

- The summary for a fake W-9 and a fake statement counts each kind right, and its JSON holds no raw fake SSN, account number, phone, email, street or file name.
- With the vault locked, the summary route returns the locked error.
- With no folder picker, the files state appears and its picks are sent the same way; unreadable types are skipped and never sent; a failed file shows its error and the others still go.
- "Next: sort and post" stays disabled until the tick; with reduced motion the result shows with no animation.
- Each step 5 call goes to the right route with the right body (fake `fetch`); a failed layout preview saves no profile; posting a duplicate is blocked until "Post anyway"; a server error appears next to its action; discard asks for a confirm and is hidden once a row is posted.

## Frontend rules

- A screen is one folder, `src/features/<name>/`, with a `route.tsx` that exports `step` and `label` so the shell puts it on the path. Call the backend only through `src/shared/api.ts`; a feature may have its own `api.ts` that wraps it.
- Use the theme's classes and tokens only; no new colours or fonts. Follow `docs/design/ledger-theme.md`.
- Plain words on screen, labels on every field, keyboard reachable, errors next to the field that caused them, `prefers-reduced-motion` honoured. Show tax IDs and account numbers only as their last four.
- Nothing secret or personal goes into the URL, `localStorage`, `sessionStorage`, logs or the console.

## How to run this (Veeresh's rules)

- Work in these steps, writing one checkpoint line at the end of each: step, turns used, files read, and the usage your tool shows (or "Data not available."). If pstack skills are installed in this session, use them by these names; if not, do each step inline and say so once.
  1. `pstack:sharpen`: restate the slice, the owned files, the helper split and the gates in ten lines or fewer, and agree the interfaces.
  2. `pstack:swarm`: start the helpers as subagents on the cheaper model tier, at most 3, each with a 10-turn cap. Give each helper only its file list, the agreed interfaces and the tests it must make pass, never the wiki or the whole repo.
  3. `pstack:ralph`: integrate and iterate until the gates pass, at most 3 rounds.
  4. `pstack:correct`: fix what the gates found, then rerun only the narrow regression.
  5. `pstack:architect`: check the diff against SOLID, the layer rules, the import boundaries and "You own".
  6. tdd throughout (failing test first), then unslop the PR body, docs and comments.
- No reviewer seat: Veeresh's architect reviews the draft PR. Don't spend turns on a review pass of your own beyond step 5.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. New routes go in an `IEndpointModule`; new adapters register through their own `IAdapterModule` in their own folder, so `Program.cs` doesn't change. No network calls, CDNs, telemetry or AI SDKs in the app. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or an AI model in code, docs, commits or the PR.

## Budget gate (the turn cap is the one you can count)

- Caps: 160k counted tokens (uncached input plus output) and 55 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 115k, 42 turns.
- Start every reply with `Turn n of 55`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, dropping first: the "Watch again" replay and the tally count-up (show the end state), then discard.
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (standard, API behaviour, browser or WebView2 support, library version or date, licence, tax rule) against a primary source before you write it. Copies of one origin count as one source.
- Tag each inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Recordkeeping support only, not legal or tax advice.

## Wiki rules

- Do not edit `wiki/log.md` or `wiki/index.md`. Put the log line you would add in the PR body under "Wiki log line".
- On a shared page, change only the `checked:` hash lines and `#L` anchors for files you changed, plus the sentences about your change.
- Use `python3 .agent/scripts/wiki_lint.py --refresh` to rewrite stale hashes instead of editing them by hand.

## Gates (paste every output in the PR body or your report)

- Each new test failing once, then passing (local output, or the two CI result lines when the .NET SDK can't install).
- `dotnet test OfflineCPA/OfflineCPA.sln`: counts, with the total on `main` before your first commit (395 after PR 67), or CI's count.
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`: counts. `npm audit --omit=dev`: 0. `npm audit`: no critical or high.
- `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` prints nothing.
- `git diff origin/main -- OfflineCPA/src/Backend/Program.cs` prints nothing.
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI is green on the draft PR.

## Git and the PR

- Conventional Commits, one commit per part is fine, for example `feat(privacy): steps 3 and 4, choose a folder and watch the privacy check`, `feat(imports): step 5, sort and post the masked rows`.
- No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body. This overrides any default attribution or footer your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M3, bring in papers, privacy check, sort and post` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`), since `gh pr create` is refused in cloud sessions. If that fails too, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per part, the gate outputs, the differences from the screen spec with reasons, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per part, tests with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.

## Screen spec (from the mockup Veeresh approved; example data only)

Every screen sits on the ledger sheet with the eyebrow "Step N of 6", a heading, a lede, then its controls, and the sheet footer from M1.

**Step 3, nothing chosen.** Heading "Choose the folder where your papers are". Lede: "Put your statements, W-2s and W-9s in one folder. Windows will ask you to pick it. Nothing is uploaded anywhere: the files are read right here on your PC." A folder box: "No folder chosen yet" and "TrueBalance can read only the folder you pick, and only while TrueBalance is open." Button "Choose a folder". Note: "Reads CSV, OFX and QFX statements, and PDF statements, W-2s and W-9s."

**Step 3, folder chosen.** Heading "TrueBalance can read this folder". Lede: "Tick what to bring in. Next comes the privacy check, before anything is saved." The folder box shows the folder name and "Read only. TrueBalance never changes, moves or deletes these files." with "Choose another folder". A list, one row per file: tick, name, type, and "skipped" for types it can't read. Line: "4 of 5 files can be read." Button "Run the privacy check on 4 files".

**Step 3, files instead.** Heading "Pick your files". Lede: "The folder picker didn't open, so pick the files instead. TrueBalance keeps an encrypted copy of each in your books." The box shows "5 files picked", "Chosen with the Windows file picker." and "Pick again". Then the same list and button.

**Step 4.** Heading "Privacy check". Lede: "Before anything is saved, TrueBalance looks for tax IDs, account numbers, addresses, phone numbers and emails, and hides each one. This all happens on this computer, and personal details never show in full on screen. Watch it work, then check it." Four phases in a row: "1. Read, Files read on this computer", "2. Find, Look for personal details", "3. Mask, Hide each one", "4. You check, Look before saving". A document panel in mono showing the preview lines with partly hidden values, for example `Tax ID •••-••-4410`, `TRANSFER TO ACCT ••••••••6721`, `PAYMENT TO •••-•••-0147`, `INVOICE FROM •••••••@•••••••.com`, `Address ••• ••••••• Ave, ••••••••`; found values get an amber label, then a strike and their token. A tally table: Kind, Found, Masked, with rows Tax IDs, Account numbers, Addresses, Phone numbers, Email addresses and "Total, N files". Before it starts: "Takes a few seconds per file." and "Start the privacy check". While running: "Reading files…" and "Skip to the result". At the end, heading "5 found, 5 hidden. Here is where each one goes." and a list: "Tax IDs: Locked in your books with the passphrase. Screens show only the last 4." "Account numbers: Only the last 4 are kept." "Addresses, phones, emails: Replaced with a short tag, so the same one is still recognized next time." "The original files: Stay in your folder, untouched. Nothing is copied out." Tick "I looked over what was found and hidden", link "Something was missed? Hide it yourself" (disabled), buttons "Watch again" and "Next: sort and post". Footer note: "No AI, no internet. Masking runs on this PC".

**Step 5.** Heading "Sort and post". Lede: "Pick a category for each row, then post it. Each post makes one balanced entry, so your CPA sees both sides." For a new layout, a box "This bank's file layout is new" with one select per column (Date, Description, Amount, Debit, Credit, Ignore), "Money out shows as" (A minus sign or A plus sign) and the button "Looks right, remember it". A table: Date, "Description, masked", Category (a select, or the category name once posted), Amount, Balance, and an action column ("Post", or "Posted"). A duplicate row shows "Same as the row above?" under its description and a "Post anyway" tick beside "Post". A total row: "Showing 5 of 49 rows" and the total. Note: "A posted entry can't be edited. A correction adds a reversing entry, so the history stays whole." Button "Next: 1099 vendors".
