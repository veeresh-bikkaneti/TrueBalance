import { api } from '../../shared/api';
import { downloadRawFile } from '../../shared/backups';
import type { Entry } from '../../shared/EntryChoice';
import type { PreviewLine } from '../../shared/PostingPreview';

/**
 * Wire shapes of PayrollEndpoints.cs, Payroll.cs, PayrollYear.cs and PayrollTaxPayments.cs.
 * Records serialize camelCase. DateOnly travels as yyyy-MM-dd. Enums travel by name.
 */
export interface FlowAccount {
  accountId: string;
  code: string;
  name: string;
}

export type PayrollTaxType =
  | 'FederalIncome'
  | 'SocialSecurity'
  | 'Medicare'
  | 'StateIncome'
  | 'FederalUnemployment'
  | 'StateUnemployment'
  | 'Other';

export type PayrollSide = 'Employee' | 'Employer';

/** "941" and "state" take a quarter; "940" is the whole year and takes none. */
export type PayrollForm = '941' | '940' | 'state';

export interface PayrollYearPerson {
  personLabel: string | null;
  box1Wages: number;
  box2FederalWithheld: number;
  box3SocialSecurityWages: number;
  box4SocialSecurityWithheld: number;
  box5MedicareWages: number;
  box6MedicareWithheld: number;
  needsDetails: boolean;
}

export interface PayrollQuarterTotals {
  quarter: number;
  runs: number;
  wages: number;
  federalWithheld: number;
  socialSecurityAndMedicare: number;
  form941Deposit: number;
  stateIncomeWithheld: number;
  recordedLines: number;
  ledgerCredits: number;
  matches: boolean;
  owed941: number;
  owedStateIncome: number;
}

/** A payroll liability account and what is owed on it now (its credit balance, never below zero). */
export interface PayrollLiabilityAccount extends FlowAccount {
  balance: number;
}

export interface PayrollYearSummary {
  year: number;
  wagesPaid: number;
  runCount: number;
  people: PayrollYearPerson[];
  quarters: PayrollQuarterTotals[];
  form940Total: number;
  owed940: number;
  totalOwed: number;
  payrollAccounts: PayrollLiabilityAccount[];
  bankAccounts: FlowAccount[];
  expenseAccounts: FlowAccount[];
}

export interface PayrollWithholdingBody {
  accountId: string;
  label: string;
  amount: number;
  taxType: PayrollTaxType;
  side: PayrollSide;
  expenseAccountId: string | null;
}

/** The POST /api/payroll request (PostPayrollRequest). Blank W-2 boxes go as null and default to gross. */
export interface PayrollRunBody {
  periodStart: string;
  periodEnd: string;
  payDate: string | null;
  personLabel: string | null;
  gross: number;
  net: number;
  wageAccountId: string;
  netAccountId: string;
  box1Wages: number | null;
  box3Wages: number | null;
  box5Wages: number | null;
  withholdings: PayrollWithholdingBody[];
}

export interface PayrollRunSaved {
  payrollId: string;
  entryId: string;
  gross: number;
  net: number;
  withheld: number;
  employerTax: number;
}

/** The body for both preview and save (PayrollTaxPaymentRequest). */
export interface PayrollTaxBody {
  datePaid: string;
  form: PayrollForm;
  year: number;
  quarter: number | null;
  paidFromAccountId: string;
  lines: { accountId: string; amount: number }[];
  entry: Entry;
  /** The bank's confirmation number, or null. Kept in the entry memo; never logged. */
  confirmation: string | null;
}

export interface EntryPreview {
  lines: PreviewLine[];
  debit: number;
  credit: number;
  balances: boolean;
}

export interface PayrollTaxPreview {
  entry: EntryPreview;
  owed: number;
  limit: number;
}

export interface PayrollTaxSaved {
  paymentId: string;
  entryId: string;
}

export const getPayrollYear = (year: number) => api<PayrollYearSummary>(`/payroll/year?year=${year}`);

export const postPayrollRun = (body: PayrollRunBody) =>
  api<PayrollRunSaved>('/payroll', { method: 'POST', body });

export const previewPayrollTax = (body: PayrollTaxBody) =>
  api<PayrollTaxPreview>('/payroll/taxes/preview', { method: 'POST', body });

export const savePayrollTax = (body: PayrollTaxBody) =>
  api<PayrollTaxSaved>('/payroll/taxes', { method: 'POST', body });

/** The year-end totals as a CSV file, saved through the same guarded call as the other exports. */
export const downloadPayrollYearCsv = (year: number) =>
  downloadRawFile(`/payroll/export?year=${year}`, `payroll-year-end-${year}.csv`);
