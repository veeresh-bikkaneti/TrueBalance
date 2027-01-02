---
checked:
  OfflineCPA/src/Application/Payroll/PayrollTaxPayments.cs: 4f92f9d543112a5ff154ed8602bb1659df813e7d
  OfflineCPA/src/Domain/Entities/PayrollRecord.cs: 92ed7350f33f48c37ccf8c58b08644bdfc6980b7
  OfflineCPA/src/Application/Payroll/Payroll.cs: 756b193c21acb0ab984cfeafdbf7432d61285109
  OfflineCPA/src/Backend/Endpoints/PayrollEndpoints.cs: d0933b646a4a6e157a1391f45eeb0303c74b0ae6
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261217205259_PayrollRecords.cs: 656d2a89e1f64edd1bc6de3f2e12a751e9831e5c
  docs/mockups/payroll.html: df848b4c3c4a59c8bbe3e53471e5860626fb8c14
---

# Payroll records

Payroll is recorded, not run. A record names a period, the gross figure, the net paid, the wage account and the withholding lines; each line names a payroll-tax liability account and an amount (repo: OfflineCPA/src/Domain/Entities/PayrollRecord.cs#L2-L177).

The record refuses a non-positive gross, net or line, and refuses lines that do not add up to gross minus net, so the parts cannot drift from the total (repo: OfflineCPA/src/Application/Payroll/Payroll.cs#L1-L127). Posting builds one balanced entry through the ledger use cases: wages and employer taxes are debited, the withholding accounts and the net cash account are credited.

Each record is one person's run with a masked label, a pay date, and a tax type and side (employee or employer) on every tax line. Paying a payroll tax only accepts an account of the payroll-liability kind (repo: OfflineCPA/src/Application/Payroll/PayrollTaxPayments.cs#L50-L62).

Routes: `GET /api/payroll` lists records, `POST /api/payroll` records and posts one, and the year view and tax payment routes sit beside them (repo: OfflineCPA/src/Backend/Endpoints/PayrollEndpoints.cs#L1-L101). The tables are in both migration sets (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261217205259_PayrollRecords.cs#L1-L40).

No screen is built yet. The approved layout lives in `docs/mockups/payroll.html` (repo: docs/mockups/payroll.html#L1-L315) and waits for the owner to say yes before any screen code.
