# W17 resume (second run, new cap 6M, stopped after TD-183)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`. Draft PR 239.

Done
- Mockups committed; votes in `votes.md`.
- Lane E: board corrections, six Later rows (TD-334 to TD-339). Lane C: platform status section.
- TD-329: built, not run end to end.
- TD-183: PDF statements use the CSV confirm step. Reviewed once; the silent page-loss finding is fixed and tested.

Open from the TD-183 review (owner decides)
- The preview matches headers by word, but the import wants `date`, `description`, `amount`, `balance` unless a bank profile is saved. "Transaction Date" fails the batch; "Running Balance" is dropped without a word. CSV does this today; PDF now does too.
- A layout confirmed for a bank's CSV also applies to its PDFs (API only; the screen always sends a layout).
- DOCX and HTML through the same importer can still drop a second table (no upload route to them was checked).

Left, in order
1. TD-329: run Backend.dll with a temp data folder, hash real AppData before and after, then tick.
2. TD-181, TD-182.
3. BG-377, 379, 380, then 376, 378 (2100 is not in the sole-proprietor chart; see votes.md).
4. Regenerate the baseline lines and rebuild docs/ (the `roadmap` CI check is red on this).
5. TD-098: owner merges or closes Dependabot PRs. Then test:layout, council, QA, CHANGELOG, advisor final review.
TD-096 waits on PR 215.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and continue W17 with a new cap."

Found Dec 31 (not fixed, not from TD-183)
- `PurgeOriginalsRouteTests.After_a_successful_purge_...` fails when the UTC date is past 2026: it uploads "now" and previews year 2026. Backend full run: 1,427 passed, 3 skipped, 2 failed; `MoneyPathTests.Fresh_books_list_1000...` passed on rerun, this one did not. Check whether the app should count an upload by local year.
