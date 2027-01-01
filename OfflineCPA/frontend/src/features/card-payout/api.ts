import { api } from '../../shared/api';
import type { Entry } from '../../shared/EntryChoice';
import type { PreviewLine } from '../../shared/PostingPreview';

/** Wire shapes of GuidedMoneyEndpoints.cs, CardPayoutUseCases.cs and CardPayout.cs (BG-379). Records serialize camelCase. */
export interface FlowAccount {
  accountId: string;
  code: string;
  name: string;
}

export interface CardPayoutRow {
  rowId: string;
  date: string;
  bankAccountId: string;
  bankCode: string;
  description: string;
  amount: number;
  status: 'pending' | 'posted';
  entryId: string | null;
}

export interface CardPayoutOverview {
  payouts: CardPayoutRow[];
  bankAccounts: FlowAccount[];
  salesAccounts: FlowAccount[];
  feeAccountCode: string;
  feeAccountName: string;
}

export interface CardPayoutBody {
  date: string;
  bankAmount: number;
  grossSales: number;
  processorFee: number;
  salesTax: number;
  salesAccountId: string;
  bankAccountId: string;
  entry: Entry;
}

export interface CardPayoutPreview {
  entry: { lines: PreviewLine[]; debit: number; credit: number; balances: boolean };
  parts: number;
}

export const getCardPayouts = () => api<CardPayoutOverview>('/guided/card-payouts');

export const previewCardPayout = (body: CardPayoutBody) =>
  api<CardPayoutPreview>('/guided/card-payouts/preview', { method: 'POST', body });

export const saveCardPayout = (body: CardPayoutBody) =>
  api<{ entryId: string }>('/guided/card-payouts', { method: 'POST', body });
