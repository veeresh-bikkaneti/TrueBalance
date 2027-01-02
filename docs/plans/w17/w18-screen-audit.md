# W18 screen audit (read-only)

Method: Grep for `<input`, `<select`, `<textarea` and `type="file"` per file in `OfflineCPA/frontend/src/features/` (test files excluded). Counts include checkboxes and are per file, so a screen's child forms are listed in the Notes column. "Example" search covered the same tree. Paper column is from grep hits and names, not a full read of each screen.

| Feature folder | Route / screen | Takes data entry? (input-like count) | Filled-in example today? | Paper the user holds |
|---|---|---|---|---|
| expenses | ExpensesScreen.tsx | yes (7; +5 MoneyIn, +3 ExpenseCorrection, +3 InsuranceQuestion) | no | receipt |
| intake | FolderScreen.tsx | yes (3) | no | bank or card statement |
| intake | PrivacyScreen.tsx | yes (1) | no | none |
| mileage | MileageScreen.tsx | yes (10) | no | none |
| reconcile | ReconcileScreen.tsx | yes (4) | no | bank statement |
| recurring | RecurringScreen.tsx | yes (23) | no | 1099 (from mentions; not read) |
| settings | SettingsScreen.tsx | yes (1; +3 BackupsTab, +6 RestoreFlow, +2 PurgePanel) | no (placeholder hint only: BackupsTab, RestoreFlow) | none |
| setup | SetupScreen.tsx | yes (3) | no | none |
| vault | VaultScreen.tsx | yes (15) | no (copy says "for example on a USB drive") | none |
| tax-payments | TaxPaymentsScreen.tsx | yes (20) | no | none in grep |
| reports | ReportsScreen.tsx | yes (16; +2 CashFlowPanel, +3 CostOfGoodsPartThree, +2 VehiclePartFour) | no | none |
| ledger | LedgerScreen.tsx | yes (26; +2 AccountKindPanel) | no | receipt (1 mention) |
| templates | TemplatesScreen.tsx | yes (1) | no | bank statement (1 mention) |
| imports | SortScreen.tsx | yes (23) | no (`imports/api.ts:100` is a code comment) | bank or loan statement; 1099 |
| papers | PapersScreen.tsx | yes (8; +1 HeaderRowPicker, +4 SkippedLines) | no | W-2, W-9, receipt, statement |
| sales-tax | SalesTaxScreen.tsx | yes (9) | no | none |
| vendors | VendorsScreen.tsx | yes (16) | no (hint text "The full number stays on the paper W-9" only) | W-9; 1099 |
| loan-payment | LoanPaymentScreen.tsx | yes (3; +13 LoanForm, +8 CardForms) | no | loan statement |
| card-payout | CardPayoutScreen.tsx | yes (9) | no | bank statement |
| customer-money | CustomerMoneyScreen.tsx | yes (4; +8 DepositFlow, +5 RefundFlow, +9 ChargebackFlow, +7 BouncedPaymentFlow) | no | invoice; bank statement |
| payroll | PayrollScreen.tsx | yes (1; +13 PayrollForms) | no | payroll report (W-2 boxes) |
| home | Home.tsx | no (0 inputs) | n/a | none |

Totals: 22 screens. 21 take data entry. 0 have a filled-in example, so 22 are missing one (Home has no entry to fill).

Paper groups: bank/card/loan statement (FolderScreen, ReconcileScreen, TemplatesScreen, SortScreen, LoanPaymentScreen, CardPayoutScreen, CustomerMoneyScreen); W-9 (VendorsScreen, PapersScreen); W-2/payroll report (PayrollScreen, PapersScreen); receipt (ExpensesScreen, LedgerScreen, PapersScreen); 1099 (SortScreen, RecurringScreen, VendorsScreen); invoice (CustomerMoneyScreen); none (the rest).

## Shared W-9 guide pattern

- No W-9 guide component exists. `grep W-9` under `OfflineCPA/frontend/src` hits only features (VendorsScreen, PapersScreen, vendors/api.ts, and their tests).
- Closest existing pattern: `OfflineCPA/frontend/src/features/vendors/VendorsScreen.tsx` (W-9 received field and last-four-only hint) with `vendors/api.ts` (last-four helper, lines 26-38).
- `OfflineCPA/frontend/src/shared/` contents (names only, not read): `guided/helpers.ts`, `guided/PostOnce.tsx`, `guided-flow.css`, `EntryChoice.tsx`, `StepEyebrow.tsx`, `PostingPreview.tsx`, `icons.tsx`, `uploads.ts`, `steps.ts`, `api.ts`, `vendors.ts`, `accounts.ts`, `dates.ts`, `theme.ts`, and others. The `guided/` folder and `EntryChoice.tsx` are the likeliest base for a shared guide.
