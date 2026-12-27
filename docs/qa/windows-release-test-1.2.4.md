# TrueBalance 1.2.4: Windows release test

Do the parts in order. Stop at the first box that fails, screenshot it, and record it.

Use made-up data only. Screen names come from the code and have not been clicked through on Windows, so a label may differ slightly.

## Part 0: protect your real books

- [ ] Close TrueBalance.
- [ ] Press Win+R, type `%LOCALAPPDATA%`, press Enter.
- [ ] Copy the `TrueBalance` folder. Name the copy `TrueBalance-KEEP`. **Do not open or change this copy.**
- [ ] Rename the original `TrueBalance` folder to `TrueBalance-REAL`.

No `TrueBalance` folder? You have no books yet, so skip to Part 1.

## Part 1: get the app

- [ ] On your PC, in the repo folder, tag the release:

```
git fetch origin
git tag v1.2.4 origin/main
git push origin v1.2.4
```

- [ ] Wait for the release workflow on GitHub to turn green. It makes a **draft** release. Keep it a draft until every part passes.
- [ ] Download `TrueBalance.exe` and `SHA256SUMS` from the draft.
- [ ] In PowerShell run `Get-FileHash TrueBalance.exe -Algorithm SHA256`. It matches the `TrueBalance.exe` line in `SHA256SUMS`, ignoring capitals.
- [ ] Start the app. It opens. If Windows warns, choose "More info", then "Run anyway". If Windows blocks it with no such choice, note that.

## Part 2: new sole proprietor books

- [ ] Set up books: **Sole proprietor**, tax year **2026**. Set a test passphrase.
- [ ] **Ledger > Opening balances:** Inventory (1200) = **400.00**. Post.
- [ ] **Ledger > Journal entry**, use "Add a line". Post these four:

| What | Account | Debit | Credit |
|---|---|---|---|
| Sale with sales tax | 1000 Operating Checking | 1080.00 | |
| | 4000 Business Income | | 1000.00 |
| | 2260 Sales Tax Payable | | 80.00 |
| Buy goods | 5000 Cost of Goods Sold | 500.00 | |
| | 1000 Operating Checking | | 500.00 |
| Year-end inventory count of 300 | 5000 Cost of Goods Sold | 100.00 | |
| | 1200 Inventory | | 100.00 |
| Pay the sales tax | 2260 Sales Tax Payable | 80.00 | |
| | 1000 Operating Checking | | 80.00 |

## Part 3: check the numbers

**Reports > Schedule C map:**

- [ ] Line 1 = **1,000.00** (not 1,080.00)
- [ ] Line 35 = **400.00**
- [ ] Line 36 = **500.00**
- [ ] Line 41 = **300.00**
- [ ] Line 42 = **600.00**
- [ ] Line 4 = **600.00**

**Reports and Ledger:**

- [ ] Operating Checking = **500.00**
- [ ] Inventory = **300.00**
- [ ] Sales Tax Payable = **0.00**
- [ ] Trial balance: debits equal credits, difference **0.00**

## Part 4: vendor tax ID

- [ ] **Vendors > Add a vendor:** name `Example Vendor`, made-up tax ID `000004321`, any W-9 date.
- [ ] Only **4321** shows, on the list and after closing and reopening the app.
- [ ] The list shows the W-9 date. A second vendor without one says none is on file.

## Part 5: backup and restore

- [ ] **Settings:** "Make a backup now".
- [ ] Post one more small journal entry, then restore that backup.
- [ ] The extra entry is gone and every number in Part 3 is back.

## Part 6: your real books, using the copy

- [ ] Close the app. In `%LOCALAPPDATA%`, delete the test `TrueBalance` folder.
- [ ] Rename `TrueBalance-REAL` back to `TrueBalance`. `TrueBalance-KEEP` stays untouched.
- [ ] Start 1.2.4 and unlock.
- [ ] Account balances and the trial balance match what you expect from before.
- [ ] Vendors show last four digits only.

**Know this first:** opening your books in 1.2.4 permanently deletes stored full vendor tax IDs. Have your signed W-9s on paper. If anything looks wrong, stop, close the app, and keep `TrueBalance-KEEP`.

## Part 7: before you publish

- [ ] A CPA has looked at the tax report. Their questions are at the end of `docs/audit/council-w11-2026-12.md`.
- [ ] Every box above is ticked.
- [ ] Publish the draft release.
