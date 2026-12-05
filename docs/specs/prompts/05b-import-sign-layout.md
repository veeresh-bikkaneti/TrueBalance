# TrueBalance prompt 05b: confirm each bank's sign layout once, and prove it with the balance

Phase: P0 follow-up | Branch: `feat/import-sign-layout` | Token cap: 60k | Estimate: 40k | Max helper seats: 1 (a reviewer; small edits stay in the main session)
Depends on: 05 merged (PR 46, `main` at `2162ed7`, 2026-11-27). Can run beside 07; see "Running beside 07".

You are working in the TrueBalance repo. This prompt is self-contained. Do this one PR only. Backend only: the screen that asks the user is prompt 10, which calls the endpoint you add here. Add no UI.

## Why

05 guesses the sign of a CSV debit column from the file itself: a negative debit counts as a refund only when the same file also holds positive debits. A file with only refunds can come out with the wrong sign. None of the tools we compared guesses this from the file. Zoho Books, GnuCash and Firefly III have the user pick the layout per import, and QuickBooks and NetSuite use one fixed format [High 3/3: https://www.zoho.com/ae/books/kb/banking/amount-column-type.html, https://code.gnucash.org/wiki/CSV_Import_Amount, https://docs.firefly-iii.org/references/data-importer/roles/]. IRS Publication 583 asks businesses to reconcile bank statements with their books each month [Moderate 1/1: https://www.irs.gov/publications/p583]. Not tax advice: this is recordkeeping for a CPA.

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/index.md`, `wiki/entities/statement-import.md` and `wiki/entities/pii-masking.md`. The files you will touch (paths under `OfflineCPA/`):
- `src/Domain/Entities/CsvMappingProfile.cs`, `src/Domain/Entities/StagedRow.cs`, `src/Domain/Entities/ImportBatch.cs`
- `src/Application/Interfaces/IStatementImporter.cs` (`CsvColumnMap`, `ParsedStatement`), `src/Application/Imports/ImportUseCases.cs`
- `src/Infrastructure/Services/CsvStatementImporter.cs` (the guess is the `positiveDebits` block), `src/Infrastructure/Data/ImportConfigurations.cs`
- `src/Backend/Endpoints/ImportEndpoints.cs`
- tests in `tests/TrueBalance.Tests/Imports/`

## Change

1. **The sign layout lives on the bank profile.**
   - Add `AmountLayout` to `CsvMappingProfile` and `CsvColumnMap`, with exactly four values:
     - `Signed`: one amount column, minus is money out.
     - `SignedReversed`: one amount column, minus is money in.
     - `DebitCredit`: separate columns, plus a `DebitsCarryMinus` flag that says whether the bank writes debits as negative numbers.
     - `Indicator`: one amount column plus an `IndicatorColumn` with the bank's own in and out markers (for example `CR` and `DB`), saved on the profile.
   - Add `LayoutConfirmed` (bool). Profiles that exist before this PR migrate as not confirmed.
   - `SaveCsvProfile` validates each layout's required columns and masks every saved value as it does today.
2. **The guess only proposes.** Keep today's rule, and add a balance test (item 4), only to pick the starting layout. Add a use case `PreviewCsvLayout(batchId, bankName?)` and `GET /api/imports/{batchId}/layout-preview`. It returns the proposed layout, whether the balance test backs it, and the first 3 rows as date, masked description, money in or money out, and amount. It writes nothing.
3. **No CSV import without a confirmed layout.** `ImportStatement` refuses a CSV batch whose profile isn't confirmed, with the fixed message "Confirm how this bank signs amounts first." The import request may carry the confirmed layout. That saves it to the profile with `LayoutConfirmed = true`, then imports. OFX is unchanged (TRNAMT is already signed), and PDF stays experimental.
4. **Prove the sign with the running balance.** When rows carry a balance, check each row: previous balance plus amount equals this balance. Try both file orders (oldest first, newest first) and pass if either holds for every row.
   - Store the result on `ImportBatch` as `BalanceCheck`: `Passed`, `Failed` or `NotAvailable`.
   - When it fails, mark every staged row of the batch so that `EnsureCanPost` needs `Reviewed = true`, as experimental rows already do.
   - If the opposite sign would pass, say so in the batch's fixed reason text. Never quote a value from the file.
5. **Category suggestion follows the payee, not the sign.** Prove with a test that a money-in row from a payee you earlier posted to an expense account is suggested that same expense account, so a vendor refund lowers the expense. Customer refunds (sales returns and allowances, Schedule C line 2 [Moderate 1/1: https://www.irs.gov/instructions/i1040sc]) need a chart account. 07 owns that account, so don't add one here.

## Tests first (tdd): each failing once, then passing

Fake data only, built with the existing fixtures. One test per item:
- each of the four layouts yields the right signs;
- a refund-only debit file under `DebitCredit` with `DebitsCarryMinus = false` comes out as money in;
- the preview writes nothing;
- an unconfirmed profile is refused, and a confirmed layout in the request saves and imports;
- the balance check passes (both orders), fails, and is not available;
- a failed check blocks posting without `Reviewed`;
- the suggestion ignores the sign;
- the 04b no-leak tests and `ImportNoLeakTests` still pass, and the preview response carries no raw description.

## Running beside 07

07 may also add a migration. Put the schema change in one migration, added as the last commit after all tests pass. If 07 merges first and GitHub shows a conflict, make `feat/import-sign-layout-2` from the latest `main`, cherry-pick every commit except the migration, regenerate it, open a new draft PR that says it replaces the old one, and close the old one. No rebase, no force push, no `git merge`.

## Budget

- `AGENTS.md` section 3 holds the rules; this header's cap wins. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- The reviewer reads only the diff and this prompt's Change list, gets at most 10k of the cap, and reports one accept or reject line per item. If its share runs out, stop and report instead of re-running it.
- Never name a vendor or model.

## Gates (paste every output)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: paste the counts (was 159 on `main`).
- `python3 .agent/scripts/wiki_lint.py`, run from the repo root, passes with no STALE entries after you update `wiki/entities/statement-import.md`.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on the draft PR.

## Git and report

- Conventional Commits, for example `feat(import): confirm each bank's sign layout once`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Open one draft PR and never merge. PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", then the test counts.
- Report (pstack:teach + i-have-adhd): line 1 is the PR link, head SHA and CI result. Then one bullet per Change item, and the one decision you need from Veeresh, if any. End with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
