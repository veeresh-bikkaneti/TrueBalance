# W17b gates (run seven). Checks run by hand from the worktree root; the unlazy scripts write approvals outside the repo.

- [ ] TD-181: a synthetic W-2 is a paper kind; SSN, EIN beyond last four and address are in nothing stored, kept file included (positive control on the input); posts nothing.
- [ ] TD-182: a synthetic W-9 PDF shows vendor name, last four and date to confirm.
- [ ] BG-380: a synthetic loan payment posts interest to expense and principal to the loan balance (sole proprietor and S corp).
- [ ] BG-377: a sales tax payment lowers the payable by that amount and adds no expense.
- [ ] BG-379: a net card deposit posts gross sales, fee and sales tax that add up to the bank line.
- [ ] BG-378: bounced, refund, chargeback and deposit held each post from a screen without overstating income (cash-sale bounce included).
- [ ] BG-376: yearly W-2 and 941/940 totals match the posted runs; paying a liability clears it.
- [ ] TD-329: real AppData and books hashes unchanged after a run on a temp data folder.
- [ ] Clock: UTC-failing tests for ReminderIcs, receipts index and PurgeOriginals year; MoneyPathTests flaky test run 20 times.
- [ ] End: dotnet test, vitest, test:layout, CI, council, black-box QA, CHANGELOG, docs/ rebuild, wiki_lint, advisor.
