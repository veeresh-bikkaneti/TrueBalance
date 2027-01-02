import { api } from '../../shared/api';
import type { Entry } from '../../shared/EntryChoice';
import type { PreviewLine } from '../../shared/PostingPreview';

/** Wire shapes of GuidedMoneyEndpoints.cs and SalesTaxPaymentUseCases.cs (BG-377). */
export interface FlowAccount {
  accountId: string;
  code: string;
  name: string;
}

export interface SalesTaxOverview {
  owed: number;
  lastPaid: string | null;
  bankAccounts: FlowAccount[];
  expenseAccounts: FlowAccount[];
}

export interface SalesTaxBody {
  datePaid: string;
  period: string;
  paidTo: string | null;
  amount: number;
  lateFee: number;
  feeAccountId: string | null;
  paidFromAccountId: string;
  entry?: Entry;
}

export interface SalesTaxPreview {
  entry: { lines: PreviewLine[]; debit: number; credit: number; balances: boolean };
  owed: number;
  limit: number;
}

export const getSalesTax = () => api<SalesTaxOverview>('/guided/sales-tax');

export const previewSalesTax = (body: SalesTaxBody) =>
  api<SalesTaxPreview>('/guided/sales-tax/preview', { method: 'POST', body });

export const saveSalesTax = (body: SalesTaxBody) =>
  api<{ entryId: string }>('/guided/sales-tax', { method: 'POST', body });
