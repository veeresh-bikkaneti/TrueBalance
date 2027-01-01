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
4. Done Dec 31: baseline lines regenerated, docs/ rebuilt.
5. TD-098: owner merges or closes Dependabot PRs. Then test:layout, council, QA, CHANGELOG, advisor final review.
TD-096 waits on PR 215.

Resume command: "Read docs/plans/w17/resume.md in .worktrees/w17 and continue W17 with a new cap."

Fixed Dec 31
- Upload year and receipts index now use the local clock, not UTC (purge and report).
- Year-dependent tests fixed (purge route, tax payments reload count).
- Noticed, not changed: the tax payments screen loads the calendar year first, then the book year.
- `MoneyPathTests.Fresh_books_list_1000...` failed once on Dec 31 and passed since; cause unknown.
