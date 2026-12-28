# Plan B: Help for app users (X2 lane B)

Branch: `feat/help-and-support`. Worktree: `.worktrees/x2-help`. Base: main `6c2e92e`.
Status: phase 1 (content and repo support files) in progress. Phase 2 waits for the council's review of the articles.

## Goal

Give people who use the Windows app plain-words help they can read offline, a clear way to ask for help without leaking private data, and a support file they can attach that holds no books data. Help stays offline. The app never sends anything itself.

## Phase 1 (this PR, no app code)

Items and done checks:

1. **Help articles**, Markdown under `OfflineCPA/frontend/src/features/help/content/`. Nine files: getting started, your daily flow, year end and CPA packet, backups and restore, forgot your passphrase, moving to a new PC, check your download, what TrueBalance never does, glossary.
   - Done: every app statement traces to code or `docs/trust.md`; no tax or recordkeeping line without a checked IRS source (none added in phase 1, so none needed); the articles don't name a tax form.
   - Verified against: `Infrastructure/Vault/EncryptedFileVault.cs` (recovery code, use consumes it, new code replaces old), `Backend/Endpoints/VaultEndpoints.cs`, `Application/Backups/MakeBackup.cs`, `frontend/src/features/settings/RestoreFlow.tsx` (removed-item list, safety copy), `Application/Papers/PaperUseCases.cs` and `Infrastructure/Papers/Kinds/StatementImportDestination.cs` (Add stages statement rows for Sort and post), `frontend/src/features/reports/ReportsScreen.tsx` (close the year, locked months), `frontend/src/features/vault/VaultScreen.tsx` (recovery code section, reset flow), `docs/trust.md`.
2. **`SUPPORT.md`** at the repo root: how to get help, what to include, never paste a passphrase, recovery code or full tax ID, public-issue warning, security note.
   - Done: links to the in-app articles; privacy list matches the issue forms.
3. **`.github/ISSUE_TEMPLATE/bug_report.yml` and `question.yml`**: privacy warning at the top, required privacy checkbox.
   - Done: both files parse as YAML (checked with `python3 -c "import yaml"`).
4. **This plan**, with the phase 2 design below.

No board rows, no CHANGELOG lines, and no mission.json change in phase 1. Board rows come with phase 2 from the reserved range TD-147 to TD-153 and BG-347 to BG-353.

## Phase 2 (after council review; not built here)

### Pages Help page

- Source: the same Markdown files as the in-app articles. Put a small converter under `site/help/`. The output goes to `docs/help/`.
- Build only on Linux or WSL, never on Windows (CRLF; the X2 pack rule). `ci.yml` line 85 lists generated paths and fails when they drift, so add `docs/help` to that list.
- No new npm or pip dependency without owner OK. If the site toolchain has no Markdown renderer, stop and ask.
- Done check: the built page has the same article text as the in-app files, and CI's generated-paths check passes.

### "Save a support file" use case

Design: an allowlist, not a filter. The masker can't reliably catch ordinary names, vendor names or amounts in free text, so the file never contains free text.

Allowlist fields only:
- app version
- Windows version (OS name and build)
- schema id (the books schema version)
- exception type name (for example `System.InvalidOperationException`)
- code location: the class, method and line number from the top stack frame

Never included: exception messages, log message text, request or response bodies, file names from the books, vendor or account names, amounts, dates from the books, tokens, and anything from the vault.

Shape:
- `Application/Support/SaveSupportFile.cs`: builds the record from the allowlist.
- Writes to `%LOCALAPPDATA%\TrueBalance\support\` (inside the one data folder that `docs/trust.md` describes).
- Route: `POST /api/support/file`, returns the path written. Local request guard applies.
- The button and its privacy note are on a screen, so they wait for an owner-OK mockup (lane M).

Route test (the test that proves it):
- Seed an exception whose message holds synthetic values: an ordinary name ("Test Person"), a vendor ("Example Vendor Supply"), an amount ("1234.56"), an account number ("000123456789"), and a tax ID in the 12-3456789 shape. Use only the synthetic fixtures under `OfflineCPA/tests/TrueBalance.Tests/Pii/Fixtures/`.
- Call the route. Read the file back.
- Assert: none of the five seeded values appear in the file, the allowlisted fields do appear, and the file has no line from the exception message.
- The test must fail when a seeded value leaks. Prove that once by temporarily adding the message to the file (not committed).

Open decisions for the council:
- Who sees the file path: show it on screen, or only in the mockup flow?
- Include the last N error codes or not? (Default: no, only the top frame.)

## Self-consistency vote

Not run in phase 1. The three-path vote on help-content format is for the council (lane E) to take after this plan. No vote is recorded here.

## Files touched in phase 1

- `OfflineCPA/frontend/src/features/help/content/01-getting-started.md` to `09-glossary.md`
- `SUPPORT.md`
- `.github/ISSUE_TEMPLATE/bug_report.yml`, `.github/ISSUE_TEMPLATE/question.yml`
- `docs/plans/x2/B-help.md` (this file)
