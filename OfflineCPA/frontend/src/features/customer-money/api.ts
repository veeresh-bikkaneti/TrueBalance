import { api } from '../../shared/api';
import type { Entry } from '../../shared/EntryChoice';
import type { PreviewLine } from '../../shared/PostingPreview';

/**
 * Wire shapes of GuidedMoneyEndpoints.cs (customer-money routes) and CustomerMoneyUseCases.cs (BG-378).
 * Records serialize camelCase. Dates are DateOnly, so they travel as yyyy-MM-dd.
 */
export interface FlowAccount {
  accountId: string;
  code: string;
  name: string;
}

/** A posted money-in entry on a bank or card account that has not bounced yet. `held` is true for a deposit still in 2500. */
export interface BounceCandidate {
  entryId: string;
  date: string;
  amount: number;
  memo: string;
  bankAccount: FlowAccount;
  held: boolean;
}

/** Read by slice 2 (Mark as earned). Typed now so the overview shape is complete. */
export interface HeldDeposit {
  entryId: string;
  date: string;
  customer: string;
  memo: string;
  amount: number;
}

/** Read by slice 2 (Won, money returned). */
export interface OpenChargeback {
  entryId: string;
  date: string;
  memo: string;
  amount: number;
}

export interface CustomerMoneyOverview {
  bankAccounts: FlowAccount[];
  incomeAccounts: FlowAccount[];
  expenseAccounts: FlowAccount[];
  bounceCandidates: BounceCandidate[];
  heldDeposits: HeldDeposit[];
  openChargebacks: OpenChargeback[];
}

export interface EntryPreview {
  lines: PreviewLine[];
  debit: number;
  credit: number;
  balances: boolean;
}

/** The Dr/Cr table only. Nothing is added or posted by a preview. */
export interface CustomerMoneyPreview {
  entry: EntryPreview;
}

/** BouncedPaymentRequest. `salesAccountId` is null for a held deposit or an invoice; `feeAccountId` is null when there is no fee. */
export interface BouncedPaymentBody {
  date: string;
  customer: string;
  amount: number;
  bankFee: number;
  salesAccountId: string | null;
  feeAccountId: string | null;
  bankAccountId: string;
  originalEntryId: string;
  entry: Entry;
}

/** RefundRequest. `amount` is the whole refund; `salesTax` is the part of it that was sales tax. */
export interface RefundBody {
  date: string;
  customer: string;
  amount: number;
  salesTax: number;
  bankAccountId: string;
  entry: Entry;
}

/** ChargebackRequest. `description` is null for the default memo; `feeAccountId` is null when there is no fee. */
export interface ChargebackBody {
  date: string;
  description: string | null;
  amount: number;
  fee: number;
  feeAccountId: string | null;
  bankAccountId: string;
  entry: Entry;
}

/** ChargebackWonRequest. The amount comes from the open chargeback, so only the bank line and date are sent. */
export interface ChargebackWonBody {
  date: string;
  chargebackEntryId: string;
  bankAccountId: string;
  entry: Entry;
}

/** DepositRequest. The money is held in 2500 Customer Deposits until the work is done. */
export interface DepositBody {
  date: string;
  customer: string;
  amount: number;
  bankAccountId: string;
  entry: Entry;
}

/** DepositEarnedRequest. No bank line and no entry choice: the held deposit moves from 2500 to income. */
export interface DepositEarnedBody {
  date: string;
  depositEntryId: string;
  salesAccountId: string;
}

export const getCustomerMoney = () => api<CustomerMoneyOverview>('/guided/customer-money');

export const previewBouncedPayment = (body: BouncedPaymentBody) =>
  api<CustomerMoneyPreview>('/guided/customer-money/bounced-payment/preview', { method: 'POST', body });

export const saveBouncedPayment = (body: BouncedPaymentBody) =>
  api<{ entryId: string }>('/guided/customer-money/bounced-payment', { method: 'POST', body });

export const previewRefund = (body: RefundBody) =>
  api<CustomerMoneyPreview>('/guided/customer-money/refund/preview', { method: 'POST', body });

export const saveRefund = (body: RefundBody) =>
  api<{ entryId: string }>('/guided/customer-money/refund', { method: 'POST', body });

export const previewChargeback = (body: ChargebackBody) =>
  api<CustomerMoneyPreview>('/guided/customer-money/chargeback/preview', { method: 'POST', body });

export const saveChargeback = (body: ChargebackBody) =>
  api<{ entryId: string }>('/guided/customer-money/chargeback', { method: 'POST', body });

export const previewChargebackWon = (body: ChargebackWonBody) =>
  api<CustomerMoneyPreview>('/guided/customer-money/chargeback-won/preview', { method: 'POST', body });

export const saveChargebackWon = (body: ChargebackWonBody) =>
  api<{ entryId: string }>('/guided/customer-money/chargeback-won', { method: 'POST', body });

export const previewDeposit = (body: DepositBody) =>
  api<CustomerMoneyPreview>('/guided/customer-money/deposit/preview', { method: 'POST', body });

export const saveDeposit = (body: DepositBody) =>
  api<{ entryId: string }>('/guided/customer-money/deposit', { method: 'POST', body });

export const previewDepositEarned = (body: DepositEarnedBody) =>
  api<CustomerMoneyPreview>('/guided/customer-money/deposit-earned/preview', { method: 'POST', body });

export const saveDepositEarned = (body: DepositEarnedBody) =>
  api<{ entryId: string }>('/guided/customer-money/deposit-earned', { method: 'POST', body });

/**
 * The overview does not say whether the books belong to a sole proprietor (6300) or an S corporation (6200),
 * so the default is the first expense account named like "Commissions" or "Other Deductions". The user can change it.
 */
export function defaultFeeAccountId(expenses: FlowAccount[]): string {
  return expenses.find((account) => /commissions|other deductions/i.test(account.name))?.accountId ?? '';
}
