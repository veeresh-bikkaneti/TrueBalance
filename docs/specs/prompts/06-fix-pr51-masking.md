# TrueBalance prompt 06-fix: close the PR 51 masking leaks before merge

Phase: P1 fix | Branch: push to `feat/pii-layer` (PR 51) | Token cap: 35k | Estimate: 22k | Max helper seats: 1 (a reviewer on a cheaper tier; edits stay in the main session)
Depends on: PR 51 open at `efbf1a9`. Do not touch PR 50.

You are working in the TrueBalance repo. This prompt is self-contained. Push fix commits to PR 51 only. Backend and wiki only.

## Why

The architect review of PR 51 ran every detector on fake values [Tested]:
- **Leak:** any number written as five or more space-separated groups stays raw. Examples: `Acct 1234 5678 9012 3456 78`, `Wire to 9876 5432 1098 7654 3210`, `Acct 123 456 789 012 345 678`, and `1234 5678 9012 3456 7890 1234`.
- **Test gap:** `MaskingPiiMasker` in `tests/TrueBalance.Tests/Pii/PiiTestDoubles.cs` builds its own list of four detectors, so the import no-leak tests never run the card, date-of-birth or address detectors. The app's `PiiModule` registers seven.
- **Missed labels and shapes:** `born 04/12/1980` and `Birth date 1980-04-12` stay raw. So do `742 Evergreen Terrace` and `PO Box 1234`, and the unit after `742 Example Street, Apt 4` (only the street part is masked).

## Read first, and nothing else until you need it

`AGENTS.md`, `wiki/entities/pii-masking.md`, then `OfflineCPA/src/Infrastructure/Pii/Detectors/BankAccountNumberDetector.cs` (`IsSpaceList`, `CandidatesFor`), `DateOfBirthDetector.cs`, `StreetAddressDetector.cs`, `OfflineCPA/src/Infrastructure/Pii/PiiModule.cs`, `tests/TrueBalance.Tests/Pii/PiiTestDoubles.cs` and `PiiCoverageTests.cs`.

## Change

1. **Mask space-grouped runs by default.** Veeresh's rule: a run of eight or more digits in space-separated groups is masked. It stays readable only when a list label comes directly before it: `Invoice`, `Invoices`, `Inv`, `Inv #`, `Check`, `Checks`, `Chk`, `Order` or `Orders`, in any case. Even then, every group must be 3 to 6 digits. Without such a label, mask it.
2. **One detector list.** Add a single source of the detector set, for example `PiiDetectors.All()`, and use it in both `PiiModule` and `MaskingPiiMasker`. Add a test that the two lists hold the same types, so they can't drift apart again. Add fake card, date-of-birth and address values to the shared fixtures, so `ImportNoLeakTests` and the other no-leak tests cover them.
3. **Date-of-birth labels:** add `born`, `birth date`, `birthdate` and `date of birth` with or without a colon. Keep "only after a label".
4. **Addresses:**
   - Add the common street suffixes from USPS Publication 28 Appendix C1, with a source link and a confidence tag in the detector comment.
   - Add `PO Box` and `P.O. Box` followed by digits.
   - Take a following unit (`Apt`, `Suite`, `Ste`, `Unit` or `#`, then the unit value) into the same match.
   - Over-masking an ordinary phrase is the safe direction. Don't tune it away.
5. **Wiki text, not just hashes.**
   - `wiki/entities/ledger.md` must say that the ledger endpoints mask entry and line memos before storage.
   - Read `wiki/overview.md` and `wiki/concepts/double-entry-invariants.md`. Change their text only if it is now wrong, and say in the PR body what you checked.
   - Update `wiki/entities/pii-masking.md` and `docs/privacy/masking-coverage.md` for items 1, 3 and 4.

## Tests first (tdd): each failing once, then passing

- each leak string above comes out masked;
- `Invoices 1001 1002 1003 1004 1005` stays readable, and `Paid 1001 1002 1003 1004 1005` is masked;
- the detector-list test, and the no-leak tests with the new fake types;
- `born`, `birth date` and `birthdate` dates are masked, and a plain statement date is not;
- `742 Evergreen Terrace`, `PO Box 1234` and `742 Example Street, Apt 4` (unit included) are masked.

## Budget

- `AGENTS.md` section 3 holds the rules; this header's cap wins. Say the cap and your estimate before the first edit, warn at 80%, and stop and ask Veeresh before you pass it.
- The reviewer reads only the diff and this Change list, gets at most 6k of the cap, and reports one accept or reject line per item. Run it once.
- Never name a vendor or model.

## Gates (paste every output)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: paste the counts (197 on PR 51 at `efbf1a9`).
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on PR 51.

## Git and report

- Conventional Commits, for example `fix(pii): mask space-grouped account numbers by default`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Push new commits to `feat/pii-layer` only. Never merge. Update the PR body's "How" and "Tests" parts.
- Report (pstack:teach + i-have-adhd): line 1 is the PR link, new head SHA and CI result. Then one bullet per Change item. End with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
