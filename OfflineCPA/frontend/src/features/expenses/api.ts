import { api } from '../../shared/api';

export interface ExpenseRow {
  id: string;
  date: string;
  paidTo: string;
  amount: number;
  purpose: string;
  paidWith: 'BusinessCard' | 'Cash' | 'PersonalCard';
  receiptKept: boolean;
  receiptPaperId: string | null;
  categoryAccountId: string | null;
  matchedStagedRowId: string | null;
  matchedEntryId: string | null;
  personalCardChoice: 'PayMeBackLater' | 'MoneyIPutIn' | null;
  sourcePaperId: string | null;
  status: 'NeedsDetails' | 'Matched' | 'ReadyToPost' | 'Posted';
  postedEntryId: string | null;
}

export interface Account {
  accountId: string;
  code: string;
  name: string;
}

export const listExpenses = () => api<ExpenseRow[]>('/expenses');

export const listAccounts = () => api<Account[]>('/ledger/balances');

export const updateExpense = (
  id: string,
  body: { categoryAccountId?: string | null; purpose?: string | null; personalCardChoice?: 'PayMeBackLater' | 'MoneyIPutIn' | null },
) => api<ExpenseRow>(`/expenses/${id}`, { method: 'PUT', body });

export const postExpense = (id: string) =>
  api<{ expenseId: string; posted: boolean; entryId: string | null; note: string }>(`/expenses/${id}/post`, {
    method: 'POST',
  });
