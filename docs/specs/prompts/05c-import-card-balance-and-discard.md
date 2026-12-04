# TrueBalance prompt 05c: read credit card balances right, and let a wrongly staged batch be discarded

Phase: P0 follow-up | Branch: `feat/import-card-balance-discard` | Token cap: 60k | Estimate: 40k | Max helper seats: 1 (a reviewer; small edits stay in the main session)
Depends on: 05b merged (PR 47, `main` at `994f008`, 2026-11-27). Can run beside 07; see "Running beside 07".

You are working in the TrueBalance repo. This prompt is self-contained. Do this one PR only. Backend only: add no UI (prompt 10 builds the screens).

## Why

PR 47 left two gaps:
1. **Credit card balances.** `RunningBalance.Check` expects "previous balance plus amount equals this balance". A card statement usually shows the amount owed, which goes up on a charge (money out). So a correct card file fails the check, and the layout preview may then propose the reversed signs.
2. **No way back from a wrong layout.** A batch staged with the wrong layout can't be imported again, and there is no way to throw its rows away. The user has to upload the file again, and the wrong rows stay pending where someone could post them.

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/index.md` and `wiki/entities/statement-import.md`. The files you will touch (paths under `OfflineCPA/`):
- `src/Domain/Ledger/RunningBalance.cs`, `src/Domain/Entities/ImportBatch.cs`, `src/Domain/Entities/StagedRow.cs`, `src/Domain/Enums/ImportStatuses.cs`
- `src/Domain/Entities/Account.cs` (`AccountType.Liability` marks a credit card; the household chart seeds one)
- `src/Application/Imports/ImportUseCases.cs` (the `ConfirmedLayout`, `ImportStatement` and `PreviewCsvLayout` use cases), `src/Application/Ledger/PostStagedRow.cs`
- `src/Infrastructure/Data/EfImportStore.cs`, `src/Infrastructure/Data/ImportConfigurations.cs`, `src/Backend/Endpoints/ImportEndpoints.cs`
- tests in `tests/TrueBalance.Tests/Imports/`

## Change

1. **The balance knows what it means.**
   - Add `BalanceMeaning` with three values:
     - `FromAccountType`, the default: owed for a `Liability` account, available for any other.
     - `Available`: previous plus amount equals this balance.
     - `Owed`: previous minus amount equals this balance.
   - Save it on the bank profile and in `ConfirmedLayout`, confirmed together with the sign layout. Existing profiles migrate as `FromAccountType`.
   - `RunningBalance.Check` takes the resolved meaning. Keep both file orders and keep the rule that both signs fitting gives `NotAvailable`.
   - `ImportStatement` resolves the meaning from the target bank account. `PreviewCsvLayout` and `GET /api/imports/{batchId}/layout-preview` take an optional `bankAccountId`. Without one, they resolve as `Available` and say so in the response.
   - When the check fails but the other meaning would pass, the batch's fixed reason text says so ("The balance column reads as an amount owed" or "as money available"), and never quotes a value from the file.
2. **Discard a staged batch and import it again.**
   - Add `StagedRowStatus.Discarded`, appended as a new value so the existing values keep their numbers. Add a use case `DiscardStagedBatch(batchId)` and `POST /api/imports/{batchId}/discard`.
   - Allowed only when no row of the batch is posted to an entry that still stands. A row whose entry has been reversed (`JournalEntryStatus.Reversed`) counts as cleared. Otherwise refuse with the fixed message "Reverse the posted entries from this batch first.", plus the count of such rows.
   - On discard, mark every row of the batch `Discarded`. Delete none, because the rows are the record of what was imported. Then set the batch back to `Queued`, clear its balance check and reason, and add `ResetCount` and `LastResetAtUtc` to it. The stored document stays, so the import can run again with a new layout without a new upload.
   - Discarded rows are left out of duplicate detection, out of the rows list (unless asked for with `?includeDiscarded=true`) and out of category suggestions. `PostStagedRow` refuses them.
3. **One additive migration**, in its own commit, added last after all tests pass.

## Tests first (tdd): each failing once, then passing

Fake data only, built with the existing fixtures. One test per item:
- a card file where the owed balance rises on charges: `Passed` on a Liability account, and `Failed` with the "amount owed" reason when the meaning is set to `Available`;
- a card export that shows the owed balance as negative numbers: `Passed` with `Available` confirmed on the profile;
- the preview, given a Liability `bankAccountId`, proposes the right signs for a card file;
- discard with nothing posted marks rows `Discarded`, re-queues the batch, and a second import with a different confirmed layout stages fresh rows with the new signs;
- discard is refused while a posted entry stands, and allowed once that entry is reversed;
- discarded rows are not flagged as duplicates of the re-import, and posting one is refused;
- the 04b no-leak tests and `ImportNoLeakTests` still pass, and the discard and preview responses carry no raw description.

## Running beside 07

07 may also add a migration. If 07 merges first and GitHub shows a conflict, make `feat/import-card-balance-discard-2` from the latest `main`, cherry-pick every commit except the migration, regenerate it, open a new draft PR that says it replaces the old one, and close the old one. No rebase, no force push, no `git merge`.

## Budget

- `AGENTS.md` section 3 holds the rules; this header's cap wins. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- The reviewer reads only the diff and this prompt's Change list, gets at most 10k of the cap, and reports one accept or reject line per item. If its share runs out, stop and report instead of re-running it.
- Never name a vendor or model.

## Gates (paste every output)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: paste the counts (was 175 on `main`).
- `python3 .agent/scripts/wiki_lint.py`, run from the repo root, passes with no STALE entries after you update `wiki/entities/statement-import.md`, and the Known limits there drop both gaps.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on the draft PR.

## Git and report

- Conventional Commits, for example `feat(import): read card balances as amount owed`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Open one draft PR and never merge. PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", then the test counts.
- Report (pstack:teach + i-have-adhd): line 1 is the PR link, head SHA and CI result. Then one bullet per Change item, and the one decision you need from Veeresh, if any. End with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
