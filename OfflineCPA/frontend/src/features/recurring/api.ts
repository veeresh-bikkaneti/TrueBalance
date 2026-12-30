import { api } from '../../shared/api';
import type { Entry } from '../../shared/EntryChoice';
import { listVendorRefs, type VendorRef } from '../../shared/vendors';

export type RecurringFrequency = 'weekly' | 'monthly' | 'yearly';
export type AccountType = 'asset' | 'liability' | 'equity' | 'revenue' | 'expense';

export interface Account {
  accountId: string;
  code: string;
  name: string;
  type: AccountType;
  isActive: boolean;
  accountKind?: string | null;
}

export interface LinkCandidate {
  entryId: string;
  date: string;
  accountName: string;
  amount: number;
  memo: string;
}

export interface RecurringDueDto {
  id: string;
  periodKey: string;
  dueDate: string;
  daysLate: number;
  payee: string;
  amount: number;
  categoryAccountId: string;
  moneyAccountId: string;
  moneyIn: boolean;
  candidates: LinkCandidate[];
  unpostedExpenseWarning: string | null;
}

export interface RecurringEntryDto {
  id: string;
  payee: string;
  moneyIn: boolean;
  amount: number;
  categoryAccountId: string;
  moneyAccountId: string;
  frequency: RecurringFrequency;
  anchorDate: string;
  nextDate: string;
  stopped: boolean;
}

export interface SkippedOccurrenceDto {
  occurrenceId: string;
  recurringEntryId: string;
  payee: string;
  periodKey: string;
  dueDate: string;
}

export interface RecentOccurrenceDto {
  occurrenceId: string;
  recurringEntryId: string;
  payee: string;
  moneyIn: boolean;
  periodKey: string;
  dueDate: string;
  state: 'posted' | 'linked';
  entryId: string | null;
  postedDate: string | null;
  amount: number;
  categoryAccountId: string;
  moneyAccountId: string;
  reversed: boolean;
  purpose?: string | null;
  vendorId?: string | null;
}

export interface RecurringOverviewDto {
  due: RecurringDueDto[];
  entries: RecurringEntryDto[];
  skipped: SkippedOccurrenceDto[];
  recent: RecentOccurrenceDto[];
}

export interface SaveRecurringRequest {
  payee: string;
  moneyIn: boolean;
  amount: number;
  categoryAccountId: string;
  moneyAccountId: string;
  frequency: RecurringFrequency;
  firstDate?: string | null;
  nextDate?: string | null;
}

export interface PostRecurringRequest {
  periodKey: string;
  date: string;
  amount: number;
  moneyAccountId: string;
  categoryAccountId: string;
  purpose?: string | null;
  vendorId?: string | null;
  entry: Entry;
}

export interface UpdateOccurrenceRequest {
  date: string;
  amount: number;
  moneyAccountId: string;
  categoryAccountId: string;
  purpose?: string | null;
  vendorId?: string | null;
  entry?: Entry | null;
}

export interface CategoryRuleDto {
  id: string;
  sortOrder: number;
  payeeContains: string;
  moneyIn: boolean;
  categoryAccountId: string;
  moneyAccountId: string;
  learned: boolean;
  createdUtc: string;
}

export interface SaveCategoryRuleCommand {
  payeeContains: string;
  moneyIn: boolean;
  categoryAccountId: string;
  moneyAccountId: string;
}

export interface CategoryRuleSuggestion {
  categoryAccountId: string;
  moneyAccountId: string;
  ruleId: string;
}

export const getRecurringOverview = () => api<RecurringOverviewDto>('/recurring');

export const createRecurringEntry = (body: SaveRecurringRequest) =>
  api<RecurringEntryDto>('/recurring', { method: 'POST', body });

export const updateRecurringEntry = (id: string, body: SaveRecurringRequest) =>
  api<RecurringEntryDto>(`/recurring/${id}`, { method: 'PUT', body });

export const stopRecurringEntry = (id: string) =>
  api<{ stopped: boolean; id: string }>(`/recurring/${id}/stop`, { method: 'POST', body: {} });

export const postRecurringOccurrence = (id: string, body: PostRecurringRequest) =>
  api<{ entryId: string; occurrenceId: string }>(`/recurring/${id}/post`, { method: 'POST', body });

export const skipRecurringOccurrence = (id: string, periodKey: string, dueDate?: string) =>
  api<SkippedOccurrenceDto>(`/recurring/${id}/skip`, { method: 'POST', body: { periodKey, dueDate } });

export const updateRecurringOccurrence = (occurrenceId: string, body: UpdateOccurrenceRequest) =>
  api<{ occurrenceId: string; entryId: string; state: 'posted' | 'linked' }>(
    `/recurring/occurrences/${occurrenceId}`,
    { method: 'PUT', body },
  );

export const deleteRecurringOccurrence = (occurrenceId: string) =>
  api<{ removed: string }>(`/recurring/occurrences/${occurrenceId}`, { method: 'DELETE' });

export const listCategoryRules = () => api<CategoryRuleDto[]>('/category-rules');

export const createCategoryRule = (body: SaveCategoryRuleCommand) =>
  api<CategoryRuleDto>('/category-rules', { method: 'POST', body });

export const updateCategoryRule = (id: string, body: SaveCategoryRuleCommand) =>
  api<CategoryRuleDto>(`/category-rules/${id}`, { method: 'PUT', body });

export const deleteCategoryRule = (id: string) =>
  api<{ deleted: string }>(`/category-rules/${id}`, { method: 'DELETE' });

export const moveCategoryRule = (id: string, up: boolean) =>
  api<CategoryRuleDto[]>(`/category-rules/${id}/move`, { method: 'POST', body: { up } });

export const suggestCategoryRule = (payee: string, moneyIn: boolean) =>
  api<CategoryRuleSuggestion | null>(
    `/category-rules/suggest?payee=${encodeURIComponent(payee)}&moneyIn=${moneyIn}`,
  );

export const listAccounts = () => api<Account[]>('/ledger/accounts');

export const getBooksKind = () =>
  api<{ current?: { kind: string } | null }>('/books/settings').then((s) => s.current?.kind ?? null);

export const listVendors = (): Promise<VendorRef[]> => listVendorRefs();

/** Active money accounts (bank/cash assets and credit card liabilities) by AccountType, so household books work too. */
export function moneyAccountsOf(accounts: readonly Account[], includeId?: string): Account[] {
  return accounts.filter(
    (a) => (a.isActive && (a.type === 'asset' || a.type === 'liability')) || (includeId !== undefined && a.accountId === includeId),
  );
}

/** Active category accounts for money in (revenue) or money out (expense). */
export function categoryAccountsOf(
  accounts: readonly Account[],
  moneyIn: boolean | null,
  includeId?: string,
): Account[] {
  if (moneyIn === null) return [];
  const wanted: AccountType = moneyIn ? 'revenue' : 'expense';
  return accounts.filter(
    (a) => (a.isActive && a.type === wanted) || (includeId !== undefined && a.accountId === includeId),
  );
}
