# W17 vote pack

Each voter answers every question alone. Offline app, money is decimal, every entry balances.
Seeded charts: `OfflineCPA/src/Infrastructure/Seed/*.json`. Drawn flows: `docs/mockups/w17-guided-flows.html`.

For each posting question give the Dr and Cr lines (account number and name) and one line of why.
Tax treatment needs an irs.gov source; say `no source` if you have none. Never invent a URL.

1. BG-377: pay collected sales tax to the state. Which accounts? Any expense?
2. BG-379: net card deposit = gross sales, processor fee, sales tax. Lines, and how they add up to the bank line. Sole proprietor fee account is 6300.
3. BG-380: loan or card payment split into principal and interest. Lines for a loan (2100) and a card (2300). Sole proprietor interest accounts are 6340/6350.
4. BG-378a: bounced customer payment. 4b: refund to a customer (4900 Sales Returns). 4c: chargeback, plus its fee. 4d: customer deposit held (new liability 2500 Customer Deposits, added on first use; a user's own 2500 is left alone). What happens later when the deposit is earned?
5. BG-376: pay withheld payroll taxes (payables 2210-2260). Lines. Which figures make the yearly W-2 and 941/940 totals, computed from posted runs?
6. TD-329: data folder comes from a command-line argument, else an environment variable, else today's default. What must a relative path, an empty value or an unwritable folder do?
7. TD-181/182: which W-2 and W-9 fields are masked before storage? Which are shown for the user to confirm? (Given: SSN, EIN beyond last four and address are masked; W-9 shows vendor name, last four and date.) Name any other field that must be masked.
8. Platform counting: a row is done when its box is checked or its status is Done; `Plan: Later` rows are left out; an Android row is one whose gap text starts `Android:`. Name any edge case this rule gets wrong on `docs/backlog/backlog.md`.
