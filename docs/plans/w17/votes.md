# W17 votes

Three independent cheaper-model seats (bookkeeper, CPA, privacy). Majority wins. No irs.gov source was found for any posting rule, so no screen states a tax rule about them [Inferred].

| Rule | Result | Vote |
|---|---|---|
| Sales tax paid | Dr 2260 / Cr bank, no expense | 3/3 |
| Card deposit | Dr bank (net), Dr 6300 fee / Cr sales (gross), Cr 2260 | 3/3. 6300 is Meals in the S-corp chart, so only sole proprietors get it offered; the mockup decides the rest |
| Loan payment split | Dr the loan account (principal), Dr interest expense / Cr bank. Loan account is picked from active liabilities; a new one takes 2100 or the next free code up to 2199 | 3/3, amended by the architect Jan 1 |
| Card payment | Never split: Dr card / Cr bank for the whole amount. Interest is recorded once as a charge on the card (Dr interest, Cr card), refused when that card and statement date already has one | Architect decision Jan 1 (replaces the split vote) |
| Bounced payment | Dr Accounts Receivable / Cr bank | 3/3 |
| Bounced held deposit | Dr 2500 / Cr bank: undoes the deposit entry. Once earned, the Bounced payment rule applies | Follows from the deposit rule; no new vote (2027-01-01) |
| Refund | Dr 4900 / Cr bank | 3/3 |
| Chargeback | Dr 4900 / Cr bank, fee Dr fee account / Cr bank | 2/3 (one seat credited Receivable) |
| Customer deposit | Dr bank / Cr 2500; when earned Dr 2500 / Cr sales | 3/3 |
| Payroll taxes paid | Dr each payrollLiability account paid (never 2260 sales tax) / Cr bank; yearly totals summed from posted runs | 3/3 |
| Data folder | argument, then variable, then default; relative path refused; empty counts as unset; unwritable folder fails loudly | 2/2 seats that answered |
| W-2/W-9 masking | SSN, EIN beyond last four, address; also birth date and bank account and routing numbers | 3/3 on the first three, 2/3 on the extras |
| Platform count | as in the prompt. Edge cases to test: `Plan: Later` in any column is Later even when ticked; prose that merely mentions it must not drop a row | 3/3 |
| Loan link to an asset already booked | Refused when the asset's purchase was paid by an imported bank line; the screen points to the "into a bank account" choice, so the bank still matches the statement | 2/2 (bookkeeper, CPA), 2027-01-02 |
