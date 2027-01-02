---
checked:
  OfflineCPA/src/Application/Payroll/PayrollTaxPayments.cs: b868cf9ed19580e7cb6b0622ca70000b7ce2da72
  OfflineCPA/src/Domain/Entities/PayrollRecord.cs: 92ed7350f33f48c37ccf8c58b08644bdfc6980b7
  OfflineCPA/src/Application/Payroll/Payroll.cs: 9792dda1680b89971f3300148c17dfecbeb29daa
  OfflineCPA/src/Backend/Endpoints/PayrollEndpoints.cs: 8fa8f72475683c0ec4fd949d1079953c9decc90a
  OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261217205259_PayrollRecords.cs: 656d2a89e1f64edd1bc6de3f2e12a751e9831e5c
  OfflineCPA/src/Application/Payroll/PayrollYearCsv.cs: 93b2678e35407c0935a592ea4950dfe4fb7ab548
  OfflineCPA/src/Infrastructure/Pii/Detectors/CardNumberDetector.cs: 8dacf86eaf5c20abf0984727f7feaacc151246d9
  docs/mockups/payroll.html: df848b4c3c4a59c8bbe3e53471e5860626fb8c14
---

# Payroll records

Payroll is recorded, not run. A record names a period, the gross figure, the net paid, the wage account and the withholding lines; each line names a payroll-tax liability account and an amount (repo: OfflineCPA/src/Domain/Entities/PayrollRecord.cs#L2-L177).

The record refuses a non-positive gross, net or line, and refuses lines that do not add up to gross minus net, so the parts cannot drift from the total (repo: OfflineCPA/src/Application/Payroll/Payroll.cs#L1-L127). Posting builds one balanced entry through the ledger use cases: wages and employer taxes are debited, the withholding accounts and the net cash account are credited.

Each record is one person's run with a masked label, a pay date, and a tax type and side (employee or employer) on every tax line. Paying a payroll tax only accepts an account of the payroll-liability kind (repo: OfflineCPA/src/Application/Payroll/PayrollTaxPayments.cs#L53-L65).

Routes: `GET /api/payroll` lists records, `POST /api/payroll` records and posts one, and the year view and tax payment routes sit beside them (repo: OfflineCPA/src/Backend/Endpoints/PayrollEndpoints.cs#L2-L111). The tables are in both migration sets (repo: OfflineCPA/src/Infrastructure/Data/Sqlite/Migrations/20261217205259_PayrollRecords.cs#L1-L40).

The year view shows what is owed on each payroll liability account, and `GET /api/payroll/export` saves the year's totals as a CSV built only from posted runs and payments (repo: OfflineCPA/src/Application/Payroll/PayrollYearCsv.cs#L1-L43).

A tax payment can carry the bank's confirmation number, kept in the entry memo and refused past 40 characters (repo: OfflineCPA/src/Application/Payroll/PayrollTaxPayments.cs#L77-L83). Known limit: saved memos pass through the masker, so a run of 13 to 19 digits that passes the card checksum is stored as a masked card number, while the preview shows it in full (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/CardNumberDetector.cs#L1-L55).

The guided payroll screen is in `OfflineCPA/frontend/src/features/payroll`. An older layout lives in `docs/mockups/payroll.html` (repo: docs/mockups/payroll.html#L1-L315) .
