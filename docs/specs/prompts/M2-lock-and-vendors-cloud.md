# TrueBalance slice M2: lock your books and keep 1099 vendors

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: MVP slice 2 of 4 (stories S3.3.1 + S3.4.1) | One draft PR | Branch: `feat/m2-lock-and-vendors`
Token cap: 170k counted | Turn cap: 60 | Estimate: 120k, 45 turns | Helpers: up to 3 cheaper-tier subagents, 10 turns each; no reviewer seat
Depends on: slice M1 (PR 67) on `main`. Runs beside M3, which owns other folders. The only slice in the MVP that changes the database. Unblocks: M4 (the Windows app) and the 1099 summary report.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder or any file outside this repo, and you don't need to. Do this one slice only, as one draft PR.

## The MVP decision (Veeresh, 2026-11-28)

TrueBalance's first release is one Windows app. `TrueBalance.exe` starts the ASP.NET backend on `127.0.0.1` and shows the React screens in its own window (WebView2), not a browser tab. Nothing runs on the internet, there is no AI, and closing the window stops the server. Docker and a browser-only version come later and reuse the same core and screens, so nothing you build may assume one of them. Personal details never show in full on screen: the UI gets masked text, kinds and last fours only.

Already on `main` (slice M1, PR 67): the ledger theme (`src/shared/theme.css`, described in `docs/design/ledger-theme.md`), the six-step path in the shell, the local server lock (loopback only, Host check, per-launch token sent by `src/shared/api.ts`, Origin check, no CORS, security headers) and step 1, set up books. Reuse all of it. Don't restyle the shell or loosen the lock.

## What this slice delivers, end to end

Step 2 lets a user lock their books with a passphrase, open them, change the passphrase, make a recovery code and reset with it, and wrong guesses get slower. Step 6 lets them keep their 1099 vendors, with each tax ID encrypted under the same passphrase and only its last four ever shown. Backend routes, database, screens and tests, in one PR.

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise run `git checkout -b feat/m2-lock-and-vendors origin/main`.
2. Check the precondition, and stop and report without changing anything if it fails: `OfflineCPA/src/Application/Charts/GetBookSettings.cs` and `OfflineCPA/frontend/src/shared/theme.css` exist on `origin/main` (slice M1 merged).
3. Tools: `node --version` 20 or later and `python3` present. `dotnet --version` should be 8.x. If it's missing, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. In earlier cloud sessions this download failed (exit 56). If it fails, don't look for another way: CI is then the backend gate, and you show test-first for the backend by pushing a commit with the new tests first, letting CI show them failing, then pushing the code (paste both CI result lines).
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

The wiki is the map, so read it instead of re-reading the code: `wiki/index.md`, `wiki/entities/uploads.md`, `wiki/entities/pii-masking.md`, `wiki/entities/data-and-migrations.md`, `wiki/entities/backend-host.md`, `wiki/entities/frontend-shell.md`, `wiki/entities/local-server-lock.md`, `docs/privacy/vault-recovery.md`, `docs/design/ledger-theme.md`. Then only the files you change. Never read a file twice in this session unless it changed.

## You own

- Vault and lock: `OfflineCPA/src/Backend/Endpoints/VaultEndpoints.cs`, `OfflineCPA/src/Application/Interfaces/IVaultControl.cs`, new `OfflineCPA/src/Application/Uploads/IWrongTryThrottle.cs`, a new folder `OfflineCPA/src/Infrastructure/Throttle/` with `WrongTryThrottle.cs` and its own `ThrottleModule.cs`, `OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs` (status, lock, the `partial` keyword) and a new `EncryptedFileVault.SecretCipher.cs` beside it, and one line in `OfflineCPA/src/Backend/Program.cs` (removing `app.MapVaultEndpoints();` once the vault routes are an endpoint module; nothing else there).
- Vendors: new `OfflineCPA/src/Domain/Entities/Vendor.cs`, new `OfflineCPA/src/Application/Vendors/**`, new `OfflineCPA/src/Application/Interfaces/ISecretCipher.cs`, new `OfflineCPA/src/Infrastructure/Vendors/**` (store and its own `IAdapterModule`), `OfflineCPA/src/Infrastructure/Data/OfflineCPADbContext.cs` (one `DbSet` and its mapping), one new migration and the model snapshot, new `OfflineCPA/src/Backend/Endpoints/VendorEndpoints.cs`.
- Frontend: new `OfflineCPA/frontend/src/features/vault/**`, new `OfflineCPA/frontend/src/features/vendors/**`, new `OfflineCPA/frontend/src/shared/vaultStatus.ts`, and in `OfflineCPA/frontend/src/shell/**` only the "Books" seal so it follows the vault state.
- Tests for all of these, a new wiki page `wiki/entities/vendors.md`, the vault sentences in `wiki/entities/uploads.md`, a link to vendors from `wiki/entities/pii-masking.md`, and the hash lines of files you changed.
- Don't touch `features/intake`, `features/imports`, `Application/Privacy`, `PrivacyEndpoints.cs` or `UploadEndpoints.cs` (slice M3 owns them), the masker's rules, the ledger, reports, or `src/shared/api.ts`.

## Change

### Part A: step 2, lock your books (story S3.3.1)

1. **Vault status, first passphrase and lock.** Add to `IVaultControl`: a status (`created`, `unlocked`) and `Lock()`, which drops the key from memory. New routes: `GET /api/vault/status` returns `{ created, unlocked }`; `POST /api/vault/setup` sets the first passphrase, only when no vault exists yet, and refuses a passphrase shorter than 12 characters in plain words; `POST /api/vault/lock` locks. The existing unlock, change-passphrase, recovery-code and recover routes keep their bodies. Move all vault routes into `VaultEndpoints` as an `IEndpointModule`, then delete the `app.MapVaultEndpoints();` line from `Program.cs`.
2. **Wrong-try slowdown.** `IWrongTryThrottle` counts wrong answers in memory, one count for the passphrase (unlock, change passphrase, make a recovery code) and one for the recovery code (recover). After 3 wrong answers in a row on a count, each new try on it waits: 1 second, then doubling, at most 5 minutes. A right answer resets that count; restarting the app resets both. While waiting, the route returns 429 with `Retry-After` and one plain message, and does not check the secret. Register it through `ThrottleModule` in `Infrastructure/Throttle/`, so the one-module-per-folder test passes.
3. **Screen.** `features/vault` is step 2 (`step: 2`, label "Lock them"). It reads the status and shows the states in the screen spec below: first, locked, slow (a countdown from `Retry-After`, the button disabled until it ends), open (change passphrase; make a recovery code, shown once with an "I wrote it down" tick before it hides; "Lock now") and recover (code plus new passphrase, then a prompt to make a new code).
4. **Books seal.** `shared/vaultStatus.ts` reads `GET /api/vault/status` once and again after any vault call, and the shell's seal shows "Books: locked" (amber) or "Books: open". Screens that need open books link to step 2 when locked.
5. **Never kept.** Passphrases and codes live only in component state, are cleared after each call, right or wrong, and are never logged, stored, put in the URL or written to the console.

### Part B: step 6, 1099 vendors (story S3.4.1)

6. **Vendor.** Name, an "issue 1099" flag, the tax ID type (SSN or EIN), the tax ID's last four, a keyed fingerprint from `IPiiMasker.MaskDetailed` (to catch a duplicate), and the encrypted tax ID. A vendor may have no tax ID yet. The name goes through the masker too, so a tax ID typed into the name field is never stored.
7. **Encryption.** `ISecretCipher` (Application) seals and opens a small value with the vault's data key, AES-256-GCM, with the vendor id as associated data. `EncryptedFileVault` implements it in the new partial file. A locked vault refuses both directions with the existing locked error. Verify the AES-GCM nonce and tag sizes on a primary source and tag them.
8. **Routes** in `VendorEndpoints` (an `IEndpointModule`): list (last four only), add, edit name and flag, replace the tax ID. No route ever returns the full number, and a malformed tax ID gets 400 in plain words. A duplicate fingerprint returns a warning with the existing vendor's name, not a silent second vendor.
9. **Migration.** One migration named for vendors. Run it on SQLite; if Docker is available, also on Postgres. Say which ran.
10. **Screen.** `features/vendors` is step 6 (`step: 6`, label "1099 vendors"), following the step 6 spec below: list, add, edit, replace the tax ID. The tax ID input is a password-style field; afterwards it shows as `***-**-1234` (SSN) or `**-***1234` (EIN), or "No W-9 yet". When the books are locked, show the locked state with a link to step 2 and save nothing.

Not in this slice: the "Paid in 2026" column (needs payments linked to vendors, a later story), offering a W-9 the privacy check found (after M3), and the 1099 summary report and its tax-ID opt-in (a later reports slice).

## Swarm slices (for helper subagents)

- Helper 1: Part A backend: `IVaultControl` status and lock, the setup and lock routes, the endpoint module move, `IWrongTryThrottle`, `Infrastructure/Throttle/`, and their tests.
- Helper 2: Part B data: `Vendor`, `ISecretCipher` and the vault partial file, `Application/Vendors`, `Infrastructure/Vendors`, the `DbContext` mapping, the migration, and their tests.
- Helper 3: Part B routes: `VendorEndpoints` and its tests, after Helper 2's interfaces are agreed.
- The main session builds both screens, `shared/vaultStatus.ts` and the seal, integrates and runs every gate.
- In `pstack:sharpen`, agree and write down: the status JSON, the 429 body and header, the `Vendor` shape, `ISecretCipher`, and the vendor route bodies.

## Tests first: each failing once, then passing

- `GET /api/vault/status` is `{ created: false, unlocked: false }` on a new install; setup with 11 characters gets 400; setup when a vault exists gets 400; after setup it's open; after lock it's locked.
- The 4th wrong unlock in a row gets 429 with `Retry-After` without checking the passphrase; a right answer after the wait resets the count. Wrong recovery codes slow recover but not unlock, and the other way round.
- The one-module-per-folder test passes with `ThrottleModule`, and `Program.cs` no longer maps vault routes itself.
- The slow state counts down and enables the button only when the wait ends; the recovery code disappears after the tick and is in no storage; passphrase fields clear after each call.
- A stored vendor row holds no tax ID digits beyond the last four (read the raw table).
- With the books locked, adding a vendor with a tax ID is refused and nothing is written.
- No route response and no log line contains the full fake tax ID.
- A second vendor with the same tax ID gets the duplicate warning.
- An encrypted value opened with another vendor's id fails.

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

- Caps: 170k counted tokens (uncached input plus output) and 60 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 120k, 45 turns.
- Start every reply with `Turn n of 60`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, dropping first: edit vendor name and flag (keep list, add and replace tax ID), then the countdown polish in item 3.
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
- `git diff origin/main -- OfflineCPA/src/Backend/Program.cs` shows only the removed `MapVaultEndpoints` line.
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI is green on the draft PR.

## Git and the PR

- Conventional Commits, one commit per part is fine, for example `feat(vault): step 2, lock, open and recover the books, slower after wrong tries`, `feat(vendors): step 6, 1099 vendors with encrypted tax IDs`.
- No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body. This overrides any default attribution or footer your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M2, lock your books and keep 1099 vendors` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`), since `gh pr create` is refused in cloud sessions. If that fails too, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per part, the gate outputs, the differences from the screen spec with reasons, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per part, tests with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.

## Screen spec (from the mockup Veeresh approved; example data only)

Every screen sits on the ledger sheet with the eyebrow "Step N of 6", a heading, a lede, then its controls, and the sheet footer from M1.

**Step 2, first time.** Heading "Lock your books with a passphrase". Lede: "Your books are kept encrypted on this PC. Only this passphrase opens them. Nobody else has a copy, us included." Fields "Passphrase" (hint "At least 12 characters. A few unrelated words work well.") and "Type it again". Button "Lock my books with this".

**Step 2, locked.** Heading "Your books are locked". Lede: "Enter your passphrase to open them on this computer." Field "Passphrase". Link "Forgot it? Use your recovery code". Button "Open my books".

**Step 2, slow.** As locked, with the message under the field: "That didn't match. After 3 wrong tries, each try waits longer. Try again in 0:08." (the countdown is live) and the button disabled.

**Step 2, recover.** Heading "Reset with your recovery code". Lede: "Type the code you wrote down and choose a new passphrase. The code works once." Fields "Recovery code" (hint "8 groups of 4. Spaces don't matter."), "New passphrase", "Type it again". Link "Back". Button "Reset passphrase".

**Step 2, open.** Heading "Your books are open". Lede: "They lock again when you close TrueBalance or press Lock now." Box "Change passphrase" with fields "Current", "New", "Type it again" and button "Change it". Box "Recovery code": "If you forget your passphrase, this code is the only way back in. A new code cancels the old one." Field "Your passphrase", button "Make a recovery code". Once made, the box shows the code in mono and: "Shown this once. Write it down and keep it with your tax papers. Anyone holding it can reset your passphrase." Tick "I wrote it down", button "Hide the code". Under the boxes: button "Lock now" and "Next: choose a folder". Footer note: "Passphrases and codes are never stored, logged or put in the address bar".

**Step 6, open books.** Heading "1099 vendors". Lede: "Contractors you paid for work. Mark the ones who may need a 1099-NEC. Your CPA confirms the yearly threshold." A table: Vendor, 1099 (Yes or No), Tax ID (masked, or "No W-9 yet"), and an "Edit" button per row. An "Add a vendor" form: Name, "May need a 1099" tick, Tax ID type (SSN or EIN), Tax ID. Note under the table: "A full tax ID is never shown on screen, in a log, or in any export."

**Step 6, locked books.** Heading "Open your books to save a tax ID". Text: "Tax IDs are locked with your passphrase, so they can only be saved while the books are open. Nothing was saved." Link "Open my books" to step 2.
