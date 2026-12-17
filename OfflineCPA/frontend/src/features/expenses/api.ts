import { api } from '../../shared/api';
import type { SplitLine } from '../../shared/splits';

export type PaidWith = 'BusinessCard' | 'Cash' | 'PersonalCard' | 'NotKnown';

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
  personalCardChoice: 'PayMeBackLater' | 'MoneyIPutIn' | null;
  sourcePaperId: string | null;
  status: 'NeedsDetails' | 'NeedsPaidWith' | 'Matched' | 'ReadyToPost' | 'Posted';
  postedEntryId: string | null;
}

export interface Account {
  accountId: string;
  code: string;
  name: string;
  type: string;
  isActive: boolean;
}

export const listExpenses = () => api<ExpenseRow[]>('/expenses');

/** The whole chart of accounts (with type and active flag) for the category and "came out of" pickers. */
export const listAccounts = () => api<Account[]>('/ledger/accounts');

export const updateExpense = (
  id: string,
  body: {
    categoryAccountId?: string | null;
    purpose?: string | null;
    personalCardChoice?: 'PayMeBackLater' | 'MoneyIPutIn' | null;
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
