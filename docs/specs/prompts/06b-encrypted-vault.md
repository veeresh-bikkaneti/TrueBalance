# TrueBalance prompt 06b: encrypted document vault

Phase: P1 | Branch: `feat/pii-vault` | Token cap: 250k counted | Estimate: 170k | Helper seats: 1 (a mid-tier reviewer; the main session builds)
Depends on: **PR 51 (06 part 1 plus 06-fix) merged.** Do not start before that. Branch from `main` after the merge. Run it after 07b's push, alone; the fences below still hold while other PRs are open.

You are working in the TrueBalance repo. This prompt is self-contained. Do this one PR only. Backend only: add no UI (prompt 10 builds the unlock screen).

## Why

Uploaded statements, W-2s and W-9s are stored as plain files. Until this PR merges, nobody should load real documents. This is the vault half of prompt 06. PR 51 did the detectors, the masking gaps and `docs/privacy.md`.

## State to check first

- Run `git log -1 origin/main` and confirm that PR 51 is in it. If it isn't, stop and tell Veeresh.
- `SecureUploadStore` implements `IDocumentVault` and writes a generated file name, unencrypted. `IDocumentVault.FindPath` returns a plain path, which `ImportStatement` and `PreviewCsvLayout` in `ImportUseCases.cs` pass to `IStatementImporter.ParseAsync(path, map)`. The folder watcher (`LocalFileProcessorService`) stores files through the vault and queues a batch. The upload route is in `UploadEndpoints.cs`.

## Before you start

- This prompt sits in `.scratch/tb-prompts/` inside the repo. Make sure `.scratch/` is listed in `.git/info/exclude` (add it if not), so nothing there is ever committed.
- If they exist, remove the leftover swarm worktrees with `git worktree remove ../tb-06b`, `../tb-06c` and `../tb-07b`, then `git worktree prune`. Delete the local branches `feat/pii-vault` and `feat/pii-detector-gaps` only if `git log origin/main..<branch>` shows no commits.
- Keep `memory/swarm-s1-06b-06c-07b-resume.md` and anything else the swarm run left out of every commit. Check `git status` before each commit.

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/index.md`, `wiki/entities/uploads.md`, `wiki/entities/statement-import.md`, `wiki/concepts/pii-boundary.md`, `docs/privacy.md`, `docs/adr/0005-pii-minimize-mask-encrypt-ai-boundary.md`.

## Change

1. **`EncryptedFileVault`** implements `IDocumentVault` and replaces `SecureUploadStore` for every new upload and every folder-watch file.
   - Use AES-GCM from .NET built-ins, with a fresh nonce per file. Store the nonce and tag with the file.
   - The key comes from a passphrase. Arena PBKDF2 (built in) against Argon2id (needs a vetted, pinned package that works offline), cite sources for the parameters, and pick one.
2. **Vault settings** (salt, KDF parameters, a key check value) live in a file beside the vault, not in the database. Use no migration.
3. **Unlock:** `POST /api/vault/unlock` takes the passphrase and keeps the derived key in memory only, never on disk or in logs. A wrong passphrase fails closed. The first unlock with no settings file creates the vault. While the vault is locked, upload, folder-watch intake, import and preview all refuse with the fixed message "Unlock the books first.".
4. **No plain copy on disk.**
   - Replace `FindPath` with a method that opens a decrypted read stream.
   - Change `IStatementImporter.ParseAsync` to take a stream, and update the CSV, OFX and PDF importers and the import use cases to match.
   - Delete any staging or temp copy after import.
5. **Existing plain files:** a one-time "encrypt existing uploads" use case encrypts each plain file, checks that it decrypts, then deletes the plain copy. Run it at first unlock, and make it safe to run twice.
6. **Purge originals:** a use case and route that refuses unless the request confirms. Its response warns about IRS record retention periods (cite the IRS "How long should I keep records" page with a confidence tag). It deletes stored documents only, never ledger entries or staged rows.
7. **Docs and wiki:** update `docs/privacy.md` (uploads are now encrypted, and how the key is held), plus `wiki/entities/uploads.md`, `wiki/entities/statement-import.md` and `wiki/concepts/pii-boundary.md`.

Not in this PR: the field protector, masked-by-default exports and moving memo masking into the use case. Prompt 08 does those.

## Tests first (tdd): each failing once, then passing

Fake values only, from the shared fixtures:
- vault round trip; a wrong passphrase fails closed; a tampered file fails to decrypt;
- a locked vault refuses upload, folder intake, import and preview with the fixed message;
- the vault files on disk contain none of the fake SSNs, account numbers, card numbers or descriptions;
- import works from the decrypted stream, and no plain copy is left in the upload or temp folders afterwards;
- encrypting existing uploads is safe to run twice and leaves no plain file;
- purge refuses without confirmation, and leaves ledger and staged rows alone;
- every existing no-leak test and `ImportNoLeakTests` still pass.

## Running beside 07b and 06c (ownership fences)

07b may run at the same time on `feat/tax-maps` (PR 50), and 06c on `feat/pii-detector-gaps`.
- **06b owns:** `IDocumentVault`, `SecureUploadStore`, the new vault classes, `UploadEndpoints.cs`, `LocalFileProcessorService.cs`, the new vault routes, `IStatementImporter` and the importers, the import use cases and their tests (including `ImportNoLeakTests`), everything under `OfflineCPA/src/Infrastructure/Pii/` except `Detectors/` and `PiiModule.cs`, new vault code under `OfflineCPA/src/Infrastructure/Vault/`, `docs/privacy.md`, and the uploads, import and PII wiki pages. Link any new wiki page from `wiki/concepts/pii-boundary.md`, not from `wiki/index.md`.
- **06c owns:** `OfflineCPA/src/Infrastructure/Pii/Detectors/`, `PiiModule.cs`, `OfflineCPA/src/Domain/Pii/`, the detector, policy and coverage tests, `tests/TrueBalance.Tests/Pii/Fixtures/FakePii.cs`, `docs/privacy/masking-coverage.md` and `wiki/entities/pii-masking.md`. 06b reads `FakePii` but never edits it: put any new fake documents in a new `Fixtures/FakeVaultDocs.cs`.
- **07b owns:** `Account.cs`, the seeds, the seeder, `tax-maps/`, `TaxMaps/`, the DbContext, `ci.yml`, `wiki/index.md`, the chart and data wiki pages, and the only migration. **06b adds no migration and no column.** If you find you need one, stop and ask Veeresh.
- **Shared file:** `OfflineCPA/src/Backend/Program.cs`. Add your wiring as one contiguous block, or better, in a vault module class.
- If 07b or 06c merges first and GitHub shows a conflict, make `feat/pii-vault-2` from the latest `main` and cherry-pick your commits. Open a new draft PR that says it replaces the old one, then close the old one. No rebase, no force push, no `git merge`.

## Budget

- Counted tokens are uncached input plus output, for the main session and every helper together. Cached input is reported but not counted.
- Build in the main session. Start no builder helper: on 2026-11-27 each helper used 43k to 75k counted tokens re-reading the repo before it wrote anything. This overrides the main-session scope line in `AGENTS.md` section 3 for this PR only.
- Keep every file you create inside the repo. Do not read or write outside it, and never create a worktree outside it.
- `AGENTS.md` section 3 holds the rules; this header's cap wins. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- The reviewer reads only the diff and this Change list, gets at most 12k, reports one accept or reject line per item, and runs once.
- If the cap gets close, finish items 1 to 4 first (encryption, unlock and no plain copy), push, and report 5 to 7 as left.
- Never name a vendor or model.

## Facts (Veeresh's source rules)

- Verify every external fact (IRS line, threshold, standard, library behavior, version) against a primary source before you write it. Copies of one origin count as one source.
- Tag each one inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Not legal or tax advice: frame IRS items as recordkeeping for a CPA.

## How to run this

- The main session plans, builds, integrates and verifies. The only helper is the reviewer named in the header. Never name a specific model in code, docs or commits.
- pstack steps, in order (inline if pstack isn't installed): sharpen, statechart, swarm (split the work into slices, then do them one after another in the main session), architect, arena (two options for the riskiest choice, pick one with one reason), how, tdd (failing test first; run only the narrow regression the gates need), unslop (PR body, docs, comments).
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

- Conventional Commits, for example `feat(vault): encrypt uploads at rest with a passphrase key`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Open one draft PR and never merge. PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", then the test counts.
