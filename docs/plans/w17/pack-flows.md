# Flow pack: BG-377, BG-379, BG-380

Read `flows.md`, `votes.md`, your row in `docs/backlog/backlog.md` (grep the id; "Done when" is the acceptance test) and your section of `docs/mockups/w17-guided-flows.html`. Build the screen as drawn, every state. Check `wiki/` before code.

Rules (these override older notes)
- `EventLine` needs an AccountId, but Preview must not create the account. Preview shows a missing account as "will be added" (code and name); Save ensures it and uses the same line builder.
- Account helper: reuse an active account only when name and type match. If the code is free, create it there. Never use or change a user's own account that holds the code; check the code uniqueness rule and the mockup for the fallback, and test that case. It serves 1100 Accounts Receivable, 2100 Notes Payable, 2500 Customer Deposits.
- Seeds today: 1100 and 2100 exist only in the S-corp chart, 2500 in none.
- Fee account: 6300 sole proprietor, 6200 S corporation.
- Save is atomic: account, entry, link and bank row status all succeed or all fail. A refused or locked save leaves no new account.
- Lock walk (`tests/.../Ledger/LockGuardWalkTests.cs`, red on CI once already): each write use case calls `BookPeriods`, or the shared poster calls it and is added to `Guards`. Add a locked-period test.
- Money is decimal; every entry balances. No tax-rule text on any screen.
- Tests per flow: new, pending and already-posted bank rows; route test from fresh books; screen test with the real response shape; upgrade test if the schema or seeds change. Synthetic data only.
- Do not build BG-376 or BG-378.

Worker rules: work only in `C:\Users\veere\source\repos\TrueBalance\.worktrees\w17`. Never call git. Every test command has a 10-minute limit. Run only the tests you touched plus `LockGuardWalk`. Do not edit docs/backlog, CHANGELOG or docs/ build output. Report in 300 words at most: files, test names, results, mockup differences.

## Run 14 additions (2027-01-01)

BG-379 (screen; backend is in `Application/GuidedMoney/CardPayout*.cs`, routes in `Backend/Endpoints/GuidedMoneyEndpoints.cs`):
- Copy every registration point from `features/sales-tax` (route, menu, layout test list).
- Screen at mockup `#card-deposit`: empty, mismatch error on the processor fee field, saved.
- Hide or mark already-split rows in the payout list. A reversed split is available again.
- Add an S-corporation test: fee account is 6200 and 6300 is not offered.
- No refusal text may say "payment" for a deposit.
- The screen test mocks the real response shape read from the C# records.

BG-380 (overrides older card-split text anywhere):
- Loan payment splits principal and interest. Picker lists active liabilities. A new loan account takes 2100, or the next free code up to 2199.
- A card payment is never split: Dr card, Cr bank, whole amount.
- Card interest is its own charge (Dr interest, Cr card). Refuse when the books already hold one for that card and statement date. Check the books, not only links. Reversed entries do not block.
