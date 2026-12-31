import { api } from '../../shared/api';
import { downloadRawFile } from '../../shared/backups';
import type { Entry } from '../../shared/EntryChoice';

/** Wire values from TaxPaymentChoices and TaxPaymentRules (TD-038). */
export type EntryMode = 'posted' | 'linked' | 'recordOnly';

export interface TaxPaymentRow {
  id: string;
  taxYear: number;
  datePaid: string;
  quarter: number | null;
  who: string;
  shareholderId: string | null;
  shareholderName: string | null;
  federal: boolean;
  stateName: string | null;
  type: string;
  amount: number;
  confirmation: string | null;
  paidFromAccountId: string | null;
  companyAccountId: string | null;
  paperId: string | null;
  entryId: string | null;
  entryMode: EntryMode;
  entryReversed?: boolean;
}

export interface QuarterTotal {
  quarter: number;
  federal: number;
  state: number;
}

export interface ShareholderRow {
  id: string;
  name: string;
}

export interface TaxPaymentsOverview {
  taxYear: number;
  /** 'sole-proprietor', 's-corporation' or 'household'. */
  booksKind: string;
  federalTotal: number;
  stateTotal: number;
  quarters: QuarterTotal[];
  payments: TaxPaymentRow[];
  shareholders: ShareholderRow[];
}

export interface LedgerAccount {
  accountId: string;
  code: string;
  name: string;
  type: string;
  isActive: boolean;
  accountKind?: string | null;
}

/** What POST and PUT send. The server derives the owner's draw account; no client id is sent for it. */
export interface SaveTaxPaymentBody {
  taxYear: number;
  who: string;
  shareholderId: string | null;
  federal: boolean;
  stateName: string | null;
  type: string;
  quarter: number | null;
  datePaid: string;
  amount: number;
  confirmation: string | null;
  paidFromAccountId: string | null;
  companyAccountId: string | null;
  paperId: string | null;
  entry?: Entry | null;
  /** Bank lines the person confirmed as a different payment, sent only after a possible-duplicate refusal. */
  differentFromLineIds?: string[];
}

export const getTaxPayments = (taxYear: number) =>
  api<TaxPaymentsOverview>(`/tax-payments?taxYear=${taxYear}`);

export const createTaxPayment = (body: SaveTaxPaymentBody) =>
  api<TaxPaymentRow>('/tax-payments', { method: 'POST', body });

export const updateTaxPayment = (id: string, body: SaveTaxPaymentBody) =>
  api<TaxPaymentRow>(`/tax-payments/${id}`, { method: 'PUT', body });

export const deleteTaxPayment = (id: string) =>
  api<{ removed: string }>(`/tax-payments/${id}`, { method: 'DELETE' });

export const addShareholder = (name: string) =>
  api<ShareholderRow>('/shareholders', { method: 'POST', body: { name } });

export const listLedgerAccounts = () => api<LedgerAccount[]>('/ledger/accounts');

/** The CSV the route returns as a file, saved through the same guarded call as backups. */
export const downloadTaxPaymentsCsv = (taxYear: number) =>
  downloadRawFile(`/tax-payments/export?taxYear=${taxYear}`, `tax-payments-${taxYear}.csv`);
