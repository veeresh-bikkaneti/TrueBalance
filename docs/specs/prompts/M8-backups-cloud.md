# TrueBalance slice M8: encrypted backup and restore

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: story S6.2.1 "Encrypted backup and restore" (the old spec is `docs/specs/prompts/13-backups.md`; this prompt replaces it where they differ) | One draft PR | Branch: `feat/m8-backups`
Token cap: 200k counted | Turn cap: 70 | Estimate: 145k, 53 turns | Helpers: up to 3 cheaper-tier builder subagents, 12 turns each, then 2 cheaper-tier domain-expert reviewers, 6 turns each
Depends on: slice M7 (PR 78, Release 2) merged on `main` at `b2d9ce1` or later. Nothing else runs beside this slice.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder, the mockup page or any file outside this repo, and you don't need to. Do this one slice only, as one draft PR.

## What this slice delivers, end to end

A person makes a backup in Settings › Backups. It is one locked file in any folder they choose (on this computer, a USB drive or another disk), holding their books, documents, templates and settings. Each backup is checked right after it is written. Home reminds them after a number of days without one. To restore, they open a backup with the passphrase their books had on the day it was made (or the recovery code from then), compare it with their books now, and confirm. TrueBalance saves the current books as a safety copy first, swaps, checks that the balances match, and locks the books. If anything fails, nothing in their books changes. Nothing goes online, nothing uses AI, and nothing is decrypted to disk outside the app's own data folder.

## Decisions already made (don't reopen them)

### What a backup holds

- Everything under the app's data folder that the books need: the encrypted books database, the books key file sealed by the vault (`<key>.vault`), `vault.json` with its key slots, every sealed document in the uploads folder, and the fingerprint key. Never the logs, never a `.machine` key file, never anything outside the data folder. Find each path through the existing host and store abstractions (`DesktopData` and the backend host's data folder for each host mode); don't hard-code Windows paths.
- The database goes in as a consistent snapshot taken while the app runs (SQLite's online backup or an equivalent that keeps it encrypted); never a raw copy of a file that may be mid-write. On Postgres, backups are out of scope this slice: the Backups tab says "Backups for a server database are made with the server's own tools" and the routes refuse with that message.

### How a backup is locked

- No new secret. The whole bundle is sealed with a key derived (HKDF-SHA256, its own info string, and a fresh random 32-byte salt per backup kept in the header) from the vault's existing data key, so no two backups share a key. AES-256-GCM in fixed-size chunks. Each chunk's nonce or associated data carries its index and a last-chunk flag, so a reordered, cut or appended file fails. A small plain header (magic, format version, the database schema's latest migration id, made-at time in UTC, app version, the HKDF salt, the vault's key-slot block) is authenticated as associated data. Nothing in the plain header is personal.
- Opening needs the data key, which comes from the backup's own `vault.json` slots: the passphrase the books had on the backup day, or the recovery code valid then. Reuse the vault's existing key derivation and slot code; don't write a second one.
- Verify the whole file before extracting anything. Extract only into a staging folder inside the data folder, only entry names from a fixed list of allowed relative paths (no `..`, no absolute paths, no links), with a cap on entry count and total size. Delete the staging folder on every path out.
- Before you choose chunk size, HKDF info and nonce layout, read the .NET `AesGcm` and `HKDF` documentation on learn.microsoft.com and tag what you rely on.

### Making a backup

- `POST /api/backups` writes `TrueBalance-YYYY-MM-DD-HHMM.tbbackup` (local time) into the chosen folder, through a temporary name, flushes it to the disk (write-through, then a flush that reaches the device), then renames. Then it opens the file afresh with the in-memory data key and verifies every chunk and entry. Only a verified file is listed as "Checked"; a failed check deletes the file and says "The backup couldn't be checked, so it was removed. Try another folder." The books must be unlocked.
- TrueBalance never deletes a backup or a safety copy on its own; the person removes old files. Books are kept for years for taxes, so old backups are theirs to keep.
- After a passphrase change, the Backups tab shows "You changed your passphrase. Older backups still open with the old one. Make a new backup now." until a backup is made.
- The backup folder is set in Settings (`PUT /api/backups/folder`). The person may pick any folder they like on this computer or a drive plugged into it (a USB drive or another disk). Backups stay local files; TrueBalance never uploads them. The folder must exist and be writable, and it can't be inside TrueBalance's own data folder, because a restore replaces that folder. A network path (one starting with `\\`, or a drive Windows reports as a network drive) is refused with the banner "That folder is on a network. Pick a folder on this computer or a drive plugged into it. TrueBalance doesn't save backups over a network." Otherwise refuse with a plain message.
- **Hard rule: no cloud, no internet, no AI (Veeresh, Dec 3: "the whole reason being we are stating no cloud needed, no internet needed, zero AI used to preocess data").** Making, checking, listing and restoring a backup, and the calendar file, open no socket and make no HTTP, DNS or other network call, and no AI or model library touches the data. The backup code takes no `HttpClient`, `INetworkGate` or AI dependency, and no screen, tip, hint or doc suggests a cloud, synced or online folder. The folder is typed or pasted; a native picker is out of scope unless the Windows host already exposes one.
- `GET /api/backups` lists the `.tbbackup` files in that folder and in the safety-copy folder: made-at (from the header), file name, size, "entries up to" (only for files this app made and checked, kept in a small local index; otherwise blank), and check status: Checked, Damaged (header unreadable or the last check failed) or Not checked.
- Store the last backup time and the reminder days (7, 14 default, 30, Never) in the existing book settings. Home shows "No backup for N days" once that many days pass, with "Remind me tomorrow" and "Make a backup". Nothing leaves the computer.
- **Calendar reminder file.** "Add reminder to my calendar (.ics)" saves a calendar file through the app's existing download path (the same one the report exports use), for any calendar app. `GET /api/backups/reminder.ics` returns one VCALENDAR with one VEVENT: a stable UID (so importing it again replaces the old one in apps that honour UID), an all-day DTSTART on the next due date, an RRULE repeating every N days to match the reminder setting, SUMMARY "Back up TrueBalance", DESCRIPTION "Open TrueBalance, go to Settings, Backups, and make a backup.", and a display VALARM. It holds no business name, no amount, no path and no link. It is disabled while the setting is "Never". No calendar connection and no network: the person opens the file themselves. Before you write it, read RFC 5545 on rfc-editor.org (UID, RRULE, VALARM, CRLF line endings and line folding) and tag what you rely on.

### Restoring

- Step 1, open: `POST /api/backups/restore/open` takes a backup (a path in the listed folders, or a file the person uploads through the screen) and either the passphrase or the recovery code. A backup from an older app version is brought up to date on the staged copy only, by running the existing migrations; a schema newer than this app knows is refused with the newer-version message. On success it returns a short-lived restore id and a summary from the staged copy: entries, last entry date, documents, locked periods. The same summary for the books now comes from the live store. The compare also names any period locked after the backup was made (its lock time from `Period.LockedAtUtc`, or "lock time not recorded"), because a restore undoes that lock, and says the history of changes after the backup date stays in the safety copy only.
- Step 2, confirm: `POST /api/backups/restore/{id}/confirm`. In order: write a safety copy of the current books (a normal verified backup into `safety-copies/` under the data folder, listed in Backups as "Safety copy" with its time); close every database connection and stop background work; swap the staged files in by renaming (keep the old files until the swap is done); open the restored database and check that the trial balance and the document count equal the step 1 summary; then lock the books (drop the data key and the books key from memory). On any failure before the final check, put the old files back and say "Nothing was restored. Your books are as they were." A failure of the final check also puts the old files back.
- The person then unlocks with the backup's passphrase. Restoring brings back that backup's `vault.json`, including its recovery slot as it was then; the done screen says "Its recovery code is the one from <date>; make a new one after you unlock." and, when the backup was brought up to date, "This backup was made with TrueBalance <version> and was brought up to date."
- Errors, each with nothing changed: wrong passphrase or code ("That passphrase doesn't open this backup. Try the one your books had on <date>, or the recovery code from then."); tampered, cut or damaged ("This backup file has been changed or is damaged. Nothing was restored. Try another backup."); newer format ("This backup was made by a newer TrueBalance. Update TrueBalance, then try again."); folder missing ("The backup folder can't be reached. Plug the drive in or pick another folder. Your books are fine.").
- Every backup, restore and failed open writes one ledger audit record with no path, file name or secret in it: add `BackupMade`, `BackupRestored` and `BackupOpenFailed` to the single `LedgerAction` list and pin their ints and strings like the others. A restore writes its record into the restored books after the swap, so the history shows it.

### Added after a bookkeeping review and a backup and security review (decided)

- **What the plain header may hold:** only the format, version, schema id, UTC time, salt, and the wrapped key slots with their key-derivation settings exactly as `vault.json` holds them. No business name, no counts, no paths. File names carry only `TrueBalance-` and the date and time. Bind a hash of the whole header into every chunk's associated data, so a header with swapped slots fails even after the key opens. Nonces are a counter under the per-backup key; cap the chunk count well below the limit the `AesGcm` docs give, and refuse larger files.
- **Restore confirmation:** step 2 needs the person to type RESTORE before "Replace my books with this backup" is enabled. An optional "Reason" (at most 200 characters, masked through `IPiiMasker` before it is stored) goes into the `BackupRestored` audit record.
- **What the compare shows:** for both sets of books, entries, last entry date, documents, trial balance (total debits and total credits), and net income to date. Below that, a table of periods with their lock state in each set of books (with lock time, or "lock time not recorded") and whether the period's totals are the same or different. The banner reads: "This restore will unlock <periods> and take <n> entries and <n> documents out of your books. You can get them back only by restoring the safety copy. If you have filed returns or given reports to your preparer for these periods, they will no longer match your books. The history of these changes stays in the safety copy only; keep it as long as you keep your records." When the backup has more than the books now, the banner says what comes back instead.
- **List of removed entries:** "Save a list of the <n> entries" saves the entries that a restore would remove as a CSV through the existing export path (formula-safe cells, masked text, no tax IDs), so the person can enter them again.
- **Safety copy:** before staging and before the safety copy, check free space on the data folder's drive and refuse with "Not enough free space for the safety copy. Free up <size> on this computer, then try again. Nothing was changed." The compare says "First a safety copy of your books as they are now is saved on this computer. If it can't be saved, nothing is changed." The done screen says "The safety copy is on this computer. Copy it to your backup drive if you want to keep it."
- **Done screen:** shows the restored trial balance next to the backup's, the locked periods as restored, and the new change-history line. Beside "Unlock my books" a "Then make a new recovery code" button opens the existing recovery-code flow after unlock.
- **Step 1:** the note "A recovery code you have already used may not open this backup."
- **Checks over time:** the pill reads "Checked <date>" (when it was last verified from the drive), each usable row has "Check again" (verify reading from the device with a fresh handle, never from a cached copy in memory), and a failed recheck turns the row Damaged.
- **A second copy is a quiet tip, never a block (Veeresh, Dec 3: "user can choose to backup where ever he wants"):** when the backup folder is on the same volume as the data folder (compare volume roots, best effort), the Backups tab shows one neutral tip: "Tip: your backups are on the same drive as your books. A second copy somewhere else, like a USB drive or another disk, keeps you covered if that drive fails." with a "Got it" button. Got it hides the tip until the backup folder changes (a local setting). The tip never blocks or delays a backup, never shows on Home or in a restore, and is not an error. No other drive warning.
- **After a period is locked:** Home shows "You locked <period>. Make a backup now to keep a copy of the closed period." until a backup is made.
- **Backups table:** columns Made, File, Entries, Documents, Locked through, Check, actions. A file this app didn't index shows "Not known" until opened.
- **Side panel notes, added:** "Anyone who has a backup file can try to guess your passphrase. Choose a long one, and keep the file somewhere safe." and "Keep backups as long as you keep your tax records; ask your preparer how long. A backup is for restoring this app. Give your preparer the reports, not this file." Make no IRS claim about how long to keep records.

## Screens (Veeresh approved these from a mockup on Dec 3, after a bookkeeping review and a backup and security review; build to this description)

The mockup's window frame is illustrative. Build the page content with the theme in `docs/design/app-theme.md` and the components already on `main` (bundled Geist, Geist Mono and Fraunces; existing tokens; no new colours or fonts). The Settings folder from M7 gains a Backups tab between Network and About.

- **Settings › Backups:** text "A backup is one locked file with your books, documents, templates and settings. Save it to any folder you like." After a backup, a success banner "Backup saved and checked." with the file name and size, and "It opens, and every file in it matches." A "Where backups go" panel with a labelled "Backup folder" field, the hint "Any folder you choose: on this computer, a USB drive or another disk.", the second-copy tip when it applies (neutral style, not a warning), "Change folder" and the primary "Make a backup now". A table: Made, File, Size, Entries up to, Check (pill: Checked, Damaged, Not checked), and a Restore button on each usable row; a damaged row is dimmed with no button. Below it "Restore from another file…". A side panel "How backups are locked": last backup, a "Remind me after" picker, the button "Add reminder to my calendar (.ics)" with the note "Saves a small calendar file that repeats every 14 days. Open it with any calendar app. Nothing is sent anywhere, and it holds no business name or numbers." (the number follows the setting), and two notes: "A backup opens with the passphrase your books have on the day you make it, or the recovery code from then. Write the date next to your passphrase. After you change your passphrase, make a new backup." and "Every backup is checked right after it is written. Nothing leaves this computer unless you move the file."
- **Home reminder:** a warning banner "No backup for 18 days. A backup keeps your books safe if something goes wrong." with "Remind me tomorrow" and the primary "Make a backup".
- **Restore, step 1 "Open the backup":** a three-step indicator (Open the backup, Compare, Done), the text "Nothing changes in your books until you confirm on the next step.", the file name and made date, a radio choice ("The passphrase my books had on <date>" or "The recovery code from then"), a password field with the hint "Typed here only; never saved or shown.", Cancel and "Open and check".
- **Restore, step 2 "Compare":** "The backup opened and every file in it matches. Here is what would change." Two panels side by side, "Your books now" and "The backup (<date>)", each with Entries, Last entry, Documents and Locked periods. A danger banner naming what will be gone ("94 entries and 14 documents added after Nov 15 will be gone from your books, and October's lock (made Nov 20) will be undone. The history of those changes stays in the safety copy.") and that a safety copy is saved first. Action bar note "Your books lock after the restore; unlock with the backup's passphrase.", Cancel and the danger button "Replace my books with this backup". When the backup has more than the books now, the banner says what comes back instead.
- **Restore, step 3 "Done":** "Restored, and the balances match the backup." plus where the safety copy is listed, the recovery-code and brought-up-to-date notes above, and the primary "Unlock my books".
- **Errors:** the four messages above plus the free-space, network-folder and folder-can't-be-reached messages, each as a banner on the step where it happens.
- Where this section and "Added after a bookkeeping review" differ, the added section wins.

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise `git checkout -b feat/m8-backups origin/main`.
2. Precondition, stop and report without changing anything if it fails: `OfflineCPA/src/Domain/Entities/VendorPayment.cs` and `OfflineCPA/frontend/src/features/settings/` exist on `origin/main` (M7 merged).
3. Tools: `node --version` 20 or later and `python3` present. Run `dotnet --list-sdks`; if no `8.0.x` line, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. If that fails, don't look for another way: CI is the backend gate, and you show test-first by pushing the new tests first, letting CI show them failing, then pushing the code (paste both CI result lines).
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

`wiki/index.md`, `wiki/entities/uploads.md` (the vault, its key slots and the recovery code), `wiki/entities/data-and-migrations.md`, `wiki/entities/windows-app.md`, `wiki/entities/backend-host.md`, `docs/design/app-theme.md`. Then only these, for shapes: `OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault*.cs`, `OfflineCPA/src/Infrastructure/BooksKeys/*.cs`, `OfflineCPA/src/Backend/Hosting/DesktopData.cs` and `BackendHost.cs`, the book settings store, `LedgerAction`, the trial balance report, `OfflineCPA/frontend/src/features/settings/*` and `features/home/*`. Never read a file twice in this session unless it changed.

## You own

- New `OfflineCPA/src/Application/Backups/**` (ports and use cases: make, list, verify, open for restore, confirm restore), new `OfflineCPA/src/Infrastructure/Backups/**` (bundle format, writer, reader, staging, file swap, local index) registered through its own `IAdapterModule`, and new `BackupEndpoints.cs` in an `IEndpointModule`.
- Small, needed changes in the vault and books key store to open a key-slot block from a backup and to drop keys on lock; the book settings fields for the backup folder, last backup time and reminder days, with one migration per store if they live in the database.
- The three new `LedgerAction` values and their pinning tests.
- `OfflineCPA/frontend/src/features/settings/**` (the Backups tab and the restore steps) and in `features/home/**` only the reminder banner.
- New `wiki/entities/backups.md`, the sentences about your change in `uploads.md`, `data-and-migrations.md` and `windows-app.md`, hash lines, and tests for all of it.

## Swarm slices (for helper subagents)

- Helper 1: the bundle format (header, chunked AEAD, entry list, caps, allowed paths), writer and reader with their tests, including every tamper and truncation case.
- Helper 2: the use cases and routes (make and verify, list and index, folder rules, open for restore with staging, confirm with safety copy, swap, final check, roll back, lock), audit records, reminder settings, and their tests.
- Helper 3: the Backups tab, the three restore steps, the error banners and the Home reminder, with their tests.
- The main session reads the .NET `AesGcm` and `HKDF` pages and RFC 5545 first (tag them), builds the calendar file, agrees the format and interfaces in `pstack:sharpen`, integrates, and runs every gate.

## Tests first: each failing once, then passing

- Round trip: a backup restored into empty books gives an identical trial balance, identical entries, and every document opens with identical bytes [Tested].
- A backup made while entries are being posted opens and balances.
- Flipping one byte anywhere, cutting the last chunk, swapping two chunks, appending bytes, or changing the header each fails with the damaged message, and nothing is extracted.
- The wrong passphrase fails closed; the recovery code valid on the backup day opens it; a backup made before a passphrase change opens with the old passphrase and not the new one.
- Two backups of the same books use different keys (different salts), and a header with its salt changed fails.
- A backup made by the previous schema (build one from the migration before `Release2`) is brought up to date on the staged copy, balances, and leaves the live books untouched until confirm; a newer schema is refused.
- The compare names a period locked after the backup date.
- The reminder file parses as RFC 5545 (CRLF line endings, folded lines, one VEVENT with UID, DTSTART, RRULE INTERVAL equal to the setting, and a VALARM), keeps the same UID when the setting changes, holds no business name, amount, path or link, and is refused while the setting is "Never".
- A newer format version is refused with its message.
- Swapping the header's slot block for one from another backup fails even with the right passphrase; the plain header holds nothing beyond the listed fields.
- Confirm is refused without the typed RESTORE; the reason is masked in the audit record.
- The compare lists a period locked after the backup with its lock time and "Different" totals, and both trial balances; the removed-entries CSV holds exactly the entries the restore removes, with formula-safe cells.
- Too little free space refuses before anything is written; Check again reads from the drive and marks a changed file Damaged; the second-copy tip shows only when the folder is on the books' drive, hides after Got it until the folder changes, and never blocks a backup. An entry named with `..`, an absolute path or a name outside the allowed list is refused.
- A backup folder on another disk or a USB drive is accepted; one inside the data folder, a network path, missing or read-only is refused.
- No network and no AI: a full make, check, restore and calendar-file run records 0 network-gate attempts (allowed or blocked), and an architecture test fails if any type in the backup feature (Application, Infrastructure and endpoint) references `System.Net.Http`, `System.Net.Sockets`, `System.Net.WebClient`, `INetworkGate` or an AI or model package. A failed check after writing deletes the file.
- Restore writes the safety copy first; a failure injected during the swap, and a failed final check, each leave the books byte-identical to before and the safety copy listed.
- After a restore the books are locked and unlock with the backup's passphrase; the audit records hold no path, file name or secret.
- No log line, API response or audit record holds a passphrase, recovery code, key, full path to the data folder, or a fake name, account number, street, phone or email from the fixtures.
- Frontend: the Backups tab lists files with the right pills; Make a backup shows the success banner; the restore steps move in order and Cancel changes nothing; the compare banner names what will be gone; each error shows its message; Home shows the reminder only after the set days and "Never" hides it.

## Frontend rules

- A screen is one folder, `src/features/<name>/`, with a `route.tsx` using the existing `section`, `icon` and `badge`. Call the backend only through `src/shared/api.ts`.
- Use the theme's tokens and classes only. Plain words on screen, labels on every field, keyboard reachable, errors next to the field that caused them.
- A passphrase or recovery code lives only in the field's state until it is sent, is cleared right after, and never goes into the URL, `localStorage`, `sessionStorage`, logs or the console.

## How to run this (Veeresh's rules)

- Run the whole slice in `/dyl-mode` (the dyl-stack plugin, layered on pstack): root causes over symptom patches, The Algorithm before design, terse verified delivery. Its `principle-the-algorithm` step (question the requirement, delete, then optimize, accelerate, automate) may question and cut how you build something, never a line under "Decisions already made", a gate or a safety rule; if you think one of those is wrong, say so in your report instead.
- Work in these steps, writing one checkpoint line at the end of each: step, turns used, files read, and the usage your tool shows (or "Data not available."). If the pstack or dyl-stack skills are not installed in this session, do each step inline and say so once.
  1. `pstack:sharpen`: restate the slice, the owned files, the helper split and the gates in ten lines or fewer, and agree the interfaces and the bundle format.
  2. `pstack:statechart`: the restore flow's states (open, staged, confirmed, safety copy written, swapped, checked, locked, rolled back) and every transition, in the PR body.
  3. `pstack:swarm`: start the helpers as subagents on the cheaper model tier, at most 3, each with a 12-turn cap. You may start them as `dyl-agent` subagents only if that agent runs on the cheaper tier; otherwise use plain subagents and give them the dyl-mode rules in one line. Give each helper only its file list, the agreed interfaces and the tests it must make pass.
  4. `pstack:ralph`: integrate and iterate until the gates pass, at most 3 rounds. Don't start a self-repeating loop beyond that.
  5. `pstack:correct`: fix what the gates found, then rerun only the narrow regression.
  6. `pstack:architect`: check the diff against SOLID, the layer rules, the import boundaries and "You own". Then run `/dyl-review` on your own diff (the normal review, not "deep", so nothing goes to an outside review service) and fix every comment it raises or say why not. Paste its green, yellow or red call in the PR body.
  6b. `/dyl-ready-pr`, only to fix merge conflicts and get CI green on the draft PR. Skip its mark-ready step and any deep review: the PR stays a draft until Veeresh's architect marks it ready, and it never merges.
  7. tdd throughout (failing test first), then unslop the PR body, docs and comments.
  6c. **Domain-expert review (Veeresh asked for it, Dec 3).** After the gates pass, start two reviewer subagents on the cheaper tier, 6 turns each, in parallel, with read-only access to the diff, the running screens (or their screenshots) and this prompt:
     - A senior bookkeeper and CPA-practice reviewer: would a small-business owner and their tax preparer trust backup and restore? Locked or filed periods, the change history, trial balances on both sides, the removed-entries list, records wording, plain words for a non-accountant.
     - A senior backup and applied-cryptography reviewer: can a non-technical owner actually recover? Lockout (old passphrase, used recovery code), one-copy risk, check-again from the drive, roll back on every failure, free space, what the plain header and file name reveal, chunk and nonce layout, staging and extraction rules.
     Each returns at most 8 findings, ranked Must, Should or Nice, each with the exact change, and tags any outside fact or marks it [Inferred]. Fix every Must, fix a Should when it fits the caps, and list everything not fixed, with the reason, in the PR body under "Domain-expert review". Paste both verdict lines in your report. They review only; they never push.
- No other reviewer seat: Veeresh's architect reviews the draft PR.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. New routes go in an `IEndpointModule`; new adapters register through their own `IAdapterModule`. No network calls, CDNs, telemetry or AI SDKs in the app; backups never go through `INetworkGate` because they never go online. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or an AI model in code, docs, commits or the PR. Never pre-fill a real bank or vendor name anywhere.

## Budget gate (the turn cap is the one you can count)

- Caps: 200k counted tokens (uncached input plus output) and 70 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 145k, 53 turns.
- Start every reply with `Turn n of 70`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, never dropping the domain-expert review, dropping first: the upload path for "Restore from another file…" (keep restoring from the listed folders), then the Home reminder (keep the setting and the calendar file), then the "Entries up to" column.
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (library behaviour, API contract, crypto parameter) against a primary source before you write it. Copies of one origin count as one source.
- Tag each inline with a link and agreeing sources over sources checked, for example `[High 3/3]` or `[Moderate 1/1]`. If you can't verify it, write "Data not available." and do not guess.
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
- `grep -rniE "synced|cloud|onedrive|dropbox|google drive|icloud" ` over the backup screens' source and copy prints nothing (no screen suggests a cloud folder).
- The Windows CI job is green and `--self-test` passes.
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with|generated by"` prints nothing.
- CI is green on the draft PR.
- Screenshots: add light and dark screenshots of Settings › Backups and restore steps 1 and 2 to the PR body if your session can run the frontend headless; otherwise say "Data not available."

## Git and the PR

- Conventional Commits, for example `feat(backups): sealed backup file with chunked authenticated encryption`, `feat(backups): make, check and list backups`, `feat(backups): restore with a safety copy and roll back`, `feat(ui): settings backups tab, restore steps and home reminder`.
- No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body. This overrides any default attribution or footer your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M8, encrypted backup and restore` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`), since `gh pr create` is refused in cloud sessions. If that fails too, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per layer, the bundle format and the restore statechart, the gate outputs, the crypto and RFC 5545 facts you read (tagged), any difference from this prompt with its reason, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd, terse as dyl-mode asks)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet each for the file format, making and checking, restore and roll back, and screens; one bullet with the two domain-expert verdicts and how many Musts were fixed; tests with exact counts; and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. Not tax advice.

Last line, always:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any figure you can't read, and say in one line why. Turns are always available from your `Turn n of 70` lines; label every reply with one.
