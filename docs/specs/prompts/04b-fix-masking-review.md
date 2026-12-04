# TrueBalance prompt 04b-fix: close five gaps in the PII masking core (PR 45)

Phase: P0 fix | Branch: `feat/pii-masking-core` (PR 45, existing) | Token cap: 60k | Estimate: 45k (first run showed 22k was too low) | Seats: main session on a cheaper model + 1 mid-tier reviewer
Depends on: PR 45 open at `f4ba944` or later.

You are working in the TrueBalance repo on PR 45's branch. You run every command. Fix the five findings below in one or more commits, push to the same branch, and do not open a new PR. Keep the design (domain `PiiPolicy`, `IPiiMasker` port, one detector per type); change only what each finding needs. Before you start, read `AGENTS.md`, `wiki/entities/pii-masking.md` and `docs/privacy/masking-coverage.md`, not the whole codebase. The findings were already reproduced by the architect, so don't re-verify them by reading; the failing tests you write in tdd are the proof. Files to touch: `Domain/Pii/PiiPolicy.cs`, `Infrastructure/Pii/Detectors/*.cs`, `Infrastructure/Pii/PiiText.cs`, `Infrastructure/Pii/LocalFingerprintKeyStore.cs`, `Backend/Extensions/PiiRedactionLoggerProvider.cs`, the five `catch (LedgerRuleException ex)` blocks in `Backend/Program.cs` (near lines 141, 153, 165, 177 and 185), `docker-compose.yml`, the Pii tests and fixtures, and the coverage doc. Work in this order and push after each group: findings 1, 4 and 5, then 2, then 3.

State the cap and your estimate first. Warn at 80% of the cap and stop before it.

## Findings (architect review, 2026-11-26)

1. **The masker throws on non-ASCII digits.** [Tested] `\d` in .NET matches every Unicode decimal digit, but the checksum and `int.Parse` calls only read `0`–`9`. `Mask("A ١٢٣٤٥٦٧٨٩ B")` and `Mask("A １２３-４５-６７８９ B")` both throw `FormatException`. A file name or log line that holds such digits crashes the request, and inside the logging wrapper the line is lost or the error repeats.
2. **Dot, underscore and slash separators slip through.** [Tested] `SSN 123.45.6789`, `Acct 1234.5678.9012`, `Acct 1234_5678_9012` and `Acct 1234/5678/9012` come back unmasked. Underscores matter most, because uploaded file names often use them (`statement_123_45_6789.pdf`).
3. **The key store can silently change the key.** [Tested]
   - A key file shorter than 16 bytes is overwritten with a new key without a word, so every earlier fingerprint stops matching. Prompt 05's matching would then fail without a sign.
   - `File.WriteAllBytes` replaces an existing file, so two processes starting at once can end up with different keys.
   - The file is created world-readable (`-rw-r--r--`).
   - Under docker-compose the default path `/app/data/pii-fingerprint.key` is not on a volume (only `data/input` and the uploads folder are), so every container rebuild makes a new key.
4. **Ledger error bodies are not masked.** [Tested by reading `Program.cs`] Five `catch (LedgerRuleException ex)` blocks return `ex.Message` as is, and those messages quote user text such as the period name. Prompt 04b says error responses never echo input values.
5. **The coverage doc doesn't match the code.** [Tested]
   - `docs/privacy/masking-coverage.md` says a bare nine-digit EIN outside the SSN and ITIN ranges is left unmasked. It is masked, as an account number (`EIN 912345678` becomes `[ACCT ****5678 …]`).
   - The doc also leaves out two false negatives the code has: 8-digit account numbers that read as a YYYYMMDD date (`20151231`), and account numbers shorter than 8 digits.

## Change

1. **Never throw, and treat every decimal digit as a digit.**
   - In `PiiPolicy.Mask`, build an ASCII copy of the text of the same length: map each Unicode decimal digit to its `0`–`9` value with `char.GetNumericValue`, and leave every other character as it is.
   - Run the detectors on that copy and take the raw spans from the original by index. Digits, last-4 and fingerprints all come from the ASCII copy, so `١٢٣٤٥٦٧٨٩` and `123456789` share a fingerprint.
   - Make every detector regex ASCII-only (`[0-9]`, or `RegexOptions.ECMAScript`).
   - In `PiiRedactionLoggerProvider`, if masking throws for any reason, log the fixed line `[log line withheld: masking failed]` with no exception, and never pass the raw text on.
2. **Accept `.`, `_` and `/` as group separators** in the formatted SSN, EIN and ITIN shapes and in account-number grouping, with one separator character used consistently within a value. Keep amounts and dates out:
   - `12,345,678.90` and `12345678.90` stay unmasked.
   - `2024.11.25`, `11/25/2024` and `2024/11/25` stay unmasked (extend the date-shape exclusion).
   - Add one test case for each value above and for each leak in finding 2.
3. **Make the key store fail closed and private.**
   - An existing file that is shorter than 16 bytes, or can't be read, throws `InvalidOperationException` with a message that names the path and says to restore the key or delete the file on purpose. It never overwrites the file.
   - Create the file with `FileMode.CreateNew`. If it already exists, read it and use it.
   - On Unix, create it as `0600` (`FileStreamOptions.UnixCreateMode = UserRead | UserWrite`). Add a test for the mode that skips on Windows.
   - Log one warning when a new key is generated, without the key or the full path.
   - In `docker-compose.yml`, add a named volume `pb-keys` mounted at `/app/keys` and set `Pii__FingerprintKeyPath=/app/keys/pii-fingerprint.key` on the backend.
   - Say in `docs/privacy/masking-coverage.md` that losing the key file breaks fingerprint matching and that the file belongs in backups. Prompt 13 covers backups.
4. **Mask the ledger error bodies.** Pass all five `LedgerRuleException` messages through `IPiiMasker.Mask`, as books-setup already does. Extend the no-leak error-body test to one ledger route, using a period name that holds a fake account number from `FakePii`.
5. **Fix the coverage doc** so it states what the code does. Correct the bare-EIN line, and add the two false negatives (8-digit date-shaped account numbers, and account numbers under 8 digits) plus any you introduce in change 2.

Rules that still hold:
- tdd: write each failing test first and show it failing once.
- Use synthetic values from `tests/TrueBalance.Tests/Pii/Fixtures/` only, and extend that folder rather than copying it.
- Domain stays free of I/O.
- Add no network calls, no AI SDKs, and no real or realistic personal data.
- Update `wiki/entities/pii-masking.md` and refresh the hashes of any page whose cited lines moved.

## Gates (paste every output)
- Each new test failing once, then passing.
- `dotnet test OfflineCPA.sln`: paste the counts (was 111).
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `docker compose config` shows the `pb-keys` volume and the key-path variable on the backend.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on PR 45.

## Git and report
- Commits use Conventional Commits, for example `fix(pii): never throw on non-ASCII digits`. No `Co-Authored-By` or AI trailer.
- No rebase, no force push, no `git merge`. Push to the same branch. PR 45 stays a draft. Never merge.
- Add a "Review fixes" list to PR 45's body, one line per finding, and update its test count.

Report (pstack:teach + i-have-adhd): line 1 is the new head SHA and the CI result, then 5 bullets (one per finding), then the budget footer:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any number you cannot measure. Never name a vendor or model.
