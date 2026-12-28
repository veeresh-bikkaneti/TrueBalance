import { api } from '../../shared/api';
import type { Entry } from '../../shared/EntryChoice';
import type { SplitLine } from '../../shared/splits';

export type InsuranceAnswer = 'none' | 'yes' | 'no' | 'notYet';
export type PaidWith = 'debitOrBank' | 'businessCard' | 'cash' | 'personalCard' | 'notKnown';
export type PersonalCardChoice = 'payMeBackLater' | 'moneyIPutIn';
export type ExpenseStatus = 'needsDetails' | 'needsPaidWith' | 'matched' | 'readyToPost' | 'posted' | 'deleted';
export type AccountType = 'asset' | 'liability' | 'equity' | 'revenue' | 'expense';

export interface ExpenseRow {
  id: string;
  date: string;
  paidTo: string;
  amount: number;
  purpose: string;
  paidWith: PaidWith;
  receiptKept: boolean;
  receiptPaperId: string | null;
  categoryAccountId: string | null;
  creditAccountId: string | null;
  matchedStagedRowId: string | null;
  matchedEntryId: string | null;
  /** True while the matched statement line is imported but not posted, so no money is in the books yet. */
  waitingForCardLine?: boolean;
  personalCardChoice: PersonalCardChoice | null;
  sourcePaperId: string | null;
  status: ExpenseStatus;
  postedEntryId: string | null;
  insuranceAnswer?: InsuranceAnswer;
  purposeRequired?: boolean;
  /** The deposit linked as the insurance payback, when there is one. */
  insuranceDeposit?: { entryId: string; date: string; amount: number } | null;
}

export interface Account {
  accountId: string;
  code: string;
  name: string;
  type: AccountType;
  isActive: boolean;
}

export const getBooksKind = () =>
  api<{ current?: { kind: string } | null }>('/books/settings').then((s) => s.current?.kind ?? null);

export const answerInsurance = (id: string, insuranceAnswer: InsuranceAnswer) =>
  api<ExpenseRow>(`/expenses/${id}`, { method: 'PATCH', body: { insuranceAnswer } });

export const linkInsuranceDeposit = (id: string, depositEntryId: string) =>
  api<ExpenseRow>(`/expenses/${id}/insurance`, { method: 'POST', body: { depositEntryId } });

export const recordMoneyIn = (body: {
  date: string;
  receivedFrom: string;
  amount: number;
  intoAccountId: string;
  categoryAccountId: string;
  entry: Entry;
}) => api<{ entryId: string }>('/money-in', { method: 'POST', body });

export interface ExpenseDetails {
  date: string;
  paidTo: string;
  amount: number;
}

/** Corrects the date, payee or amount. A posted expense is reversed and posted again by the server. */
export const editExpense = (id: string, body: ExpenseDetails) =>
  api<ExpenseRow>(`/expenses/${id}/details`, { method: 'PUT', body });

export const deleteExpense = (id: string) =>
  api<{ expenseId: string; reversed: boolean; note: string }>(`/expenses/${id}`, { method: 'DELETE' });

export const listExpenses = () => api<ExpenseRow[]>('/expenses');

/** The whole chart of accounts (with type and active flag) for the category and "came out of" pickers. */
export const listAccounts = () => api<Account[]>('/ledger/accounts');

export const updateExpense = (
  id: string,
  body: {
    categoryAccountId?: string | null;
    purpose?: string | null;
    personalCardChoice?: PersonalCardChoice | null;
    creditAccountId?: string | null;
    paidWith?: PaidWith | null;
  },
) => api<ExpenseRow>(`/expenses/${id}`, { method: 'PUT', body });

/** Posts the expense. `vendorId` links the posted entry (or the matched one) to a vendor for the 1099 summary.
 * `splitLines` files the expense under several categories in one entry; the lines must add up to the amount. */
export const postExpense = (id: string, vendorId: string | null, splitLines?: SplitLine[]) =>
  api<{ expenseId: string; posted: boolean; entryId: string | null; note: string }>(`/expenses/${id}/post`, {
    method: 'POST',
    body: splitLines ? { vendorId, splitLines } : { vendorId },
  });
