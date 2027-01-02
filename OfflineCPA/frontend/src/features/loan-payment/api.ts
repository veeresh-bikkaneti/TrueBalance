import { api } from '../../shared/api';
import type { Entry } from '../../shared/EntryChoice';
import type { PreviewLine } from '../../shared/PostingPreview';

/**
 * Wire shapes of GuidedMoneyEndpoints.cs, LoanPaymentUseCases.cs, CardPaymentUseCases.cs and CardInterestUseCases.cs (BG-380).
 * Records serialize camelCase. Dates are DateOnly, so they travel as yyyy-MM-dd.
 */
export interface FlowAccount {
  accountId: string;
  code: string;
  name: string;
}

export interface LoanAccount extends FlowAccount {
  /** What the loan still owes, as a positive number. */
  balance: number;
}

export interface InterestAccount {
  code: string;
  name: string;
}

export interface EntryPreview {
  lines: PreviewLine[];
  debit: number;
  credit: number;
  balances: boolean;
}

export interface LoanPaymentOverview {
  bankAccounts: FlowAccount[];
  loanAccounts: LoanAccount[];
  nextLoanCode: string | null;
  interestAccountCode: string;
  interestAccountName: string;
  interestAccounts: InterestAccount[];
  assetAccounts: FlowAccount[];
}

/** When a new loan was borrowed: before these books started, this year into a bank account, or this year for an asset. */
export type LoanBorrowing = 'before' | 'bank' | 'asset';

export interface LoanPaymentBody {
  date: string;
  paymentAmount: number;
  interestAmount: number;
  loanAccountId: string | null;
  newLoanName: string | null;
  bankAccountId: string;
  interestAccountCode: string;
  entry: Entry;
  /** Set only for a new loan: the balance before this payment. */
  startingBalance: number | null;
  borrowing: LoanBorrowing | null;
  /** Set only when borrowing is 'bank': the deposit already in the books, or 'new'. */
  borrowEntry: Entry | null;
  /** Set only when borrowing is 'asset'. */
  borrowAssetId: string | null;
  /** Set only when borrowing is 'bank' or 'asset'. */
  borrowedOn: string | null;
  /** Set only when borrowing is 'bank' and the amount differs from the balance. Null uses the balance. */
  borrowedAmount: number | null;
}

export interface LoanPaymentPreview {
  entry: EntryPreview;
  principal: number;
  interest: number;
  /** The starting-balance table for a new loan, or null for an existing loan. */
  borrowing: EntryPreview | null;
}

export interface CardPaymentOverview {
  bankAccounts: FlowAccount[];
  cardAccounts: FlowAccount[];
}

export interface CardPaymentBody {
  date: string;
  amount: number;
  cardAccountId: string;
  bankAccountId: string;
  entry: Entry;
}

export interface CardInterestOverview {
  cardAccounts: FlowAccount[];
  interestAccountCode: string;
  interestAccountName: string;
}

export interface CardInterestBody {
  statementDate: string;
  amount: number;
  cardAccountId: string;
  entry: Entry;
}

/** The card payment and card interest previews both return only the Dr/Cr table. */
export interface EntryOnlyPreview {
  entry: EntryPreview;
}

export const getLoanPayments = () => api<LoanPaymentOverview>('/guided/loan-payments');

export const previewLoanPayment = (body: LoanPaymentBody) =>
  api<LoanPaymentPreview>('/guided/loan-payments/preview', { method: 'POST', body });

export const saveLoanPayment = (body: LoanPaymentBody) =>
  api<{ entryId: string }>('/guided/loan-payments', { method: 'POST', body });

export const getCardPayments = () => api<CardPaymentOverview>('/guided/card-payments');

export const previewCardPayment = (body: CardPaymentBody) =>
  api<EntryOnlyPreview>('/guided/card-payments/preview', { method: 'POST', body });

export const saveCardPayment = (body: CardPaymentBody) =>
  api<{ entryId: string }>('/guided/card-payments', { method: 'POST', body });

export const getCardInterest = () => api<CardInterestOverview>('/guided/card-interest');

export const previewCardInterest = (body: CardInterestBody) =>
  api<EntryOnlyPreview>('/guided/card-interest/preview', { method: 'POST', body });

export const saveCardInterest = (body: CardInterestBody) =>
  api<{ entryId: string }>('/guided/card-interest', { method: 'POST', body });
