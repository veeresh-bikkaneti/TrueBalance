---
checked:
  OfflineCPA/src/Domain/Entities/PayrollRecord.cs: c261c256d534d5ae0ceca0841152aefc5b644bec
  OfflineCPA/src/Application/Payroll/Payroll.cs: b16d4300f1d50cacc93301e60b952c4d70a4e9a1
  OfflineCPA/src/Application/Interfaces/IPayrollStore.cs: 106379dc89e3ce775126950ac1bb61de43b39963
  OfflineCPA/src/Infrastructure/Data/EfPayrollStore.cs: b02147600afc15b88213f77ea8b1688a52adaa60
  OfflineCPA/src/Backend/Endpoints/PayrollEndpoints.cs: 9b2fd595b9c4d03b1580ef048cb8b146973c5fac
  OfflineCPA/tests/TrueBalance.Tests/Payroll/PayrollPostingTests.cs: 495e111a7719ffa55511ec75867b5fadf8358c30
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261217205259_PayrollRecords.cs: 656d2a89e1f64edd1bc6de3f2e12a751e9831e5c
  docs/mockups/payroll.html: cb36573aada2867407f823abf942a6723513245e
---

# Payroll records

Payroll is recorded, not run. A record names a period, the gross figure, the net paid, the wage account and the withholding lines; each line names a payroll-tax liability account and an amount (repo: OfflineCPA/src/Domain/Entities/PayrollRecord.cs#L1-L126).

The record refuses a non-positive gross, net or line, and refuses lines that do not add up to gross minus net, so the parts cannot drift from the total (repo: OfflineCPA/src/Application/Payroll/Payroll.cs#L1-L100). Posting builds one balanced entry through the ledger use cases: wages and employer taxes are debited, the withholding accounts and the net cash account are credited.

Routes: `GET /api/payroll` lists records, `POST /api/payroll` records and posts one (repo: OfflineCPA/src/Backend/Endpoints/PayrollEndpoints.cs#L1-L49). The tables are in both migration sets (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261217205259_PayrollRecords.cs#L1-L40).

No screen is built yet. The approved layout lives in `docs/mockups/payroll.html` (repo: docs/mockups/payroll.html#L1-L315) and waits for the owner to say yes before any screen code.
