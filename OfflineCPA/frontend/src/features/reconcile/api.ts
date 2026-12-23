import { api } from '../../shared/api';

/** One account the owner can reconcile, in the shape the ledger accounts endpoint sends. */
export interface ReconcileAccountRow {
  accountId: string;
  code: string;
  name: string;
  type: string;
  isActive: boolean;
}

/** One posted line on the reconciliation worksheet. Amount is signed: + debit, − credit. */
export interface ReconcileLine {
  entryId: string;
  date: string;
  memo: string;
  amount: number;
}

/** The record a finished reconciliation returns. Every money figure carries 2 decimals. */
export interface ReconciliationResult {
  id: string;
  accountId: string;
  accountCode: string;
  accountName: string;
  periodId: string | null;
  periodName: string | null;
  statementEndDate: string;
  statementEndingBalance: number;
  clearedSum: number;
  difference: number;
  clearedEntryIds: string[];
  finishedAtUtc: string;
}

export interface FinishReconciliationInput {
  accountId: string;
  statementEndDate: string;
  statementEndingBalance: number;
  clearedEntryIds: string[];
}

/** Whether the statement period containing the end date is reconciled (BG-237). */
export interface ReconciliationStatus {
  accountId: string;
  statementEndDate: string;
  reconciled: boolean;
}

/** The confirmation an undo returns (BG-237). */
export interface ReconciliationUndoResult {
  id: string;
  accountId: string;
  accountCode: string;
  accountName: string;
  periodId: string | null;
  periodName: string | null;
  statementEndDate: string;
  undoneAtUtc: string;
}

/** The accounts the owner can pick from, same list the ledger screen shows. */
export function listReconcileAccounts(): Promise<ReconcileAccountRow[]> {
  return api<ReconcileAccountRow[]>('/ledger/accounts');
}

/** Posted lines for the account up to the statement end date (the TD-069 worksheet). */
export async function listReconcileLines(accountId: string, through: string): Promise<ReconcileLine[]> {
  const data = await api<{ lines: ReconcileLine[] }>(
    `/reconcile/accounts/${accountId}/lines?through=${encodeURIComponent(through)}`,
  );
  return data.lines;
}

/** Finishes the reconciliation. The server refuses unless the difference is exactly 0.00. */
export function finishReconciliation(input: FinishReconciliationInput): Promise<ReconciliationResult> {
  return api<ReconciliationResult>(`/reconcile/accounts/${input.accountId}/finish`, {
    method: 'POST',
    body: {
      statementEndDate: input.statementEndDate,
      statementEndingBalance: input.statementEndingBalance,
      clearedEntryIds: input.clearedEntryIds,
    },
  });
}

/** Whether the statement period containing `through` is reconciled (BG-237). */
export function getReconciliationStatus(accountId: string, through: string): Promise<ReconciliationStatus> {
  return api<ReconciliationStatus>(
    `/reconcile/accounts/${accountId}/status?through=${encodeURIComponent(through)}`,
  );
}

/** Undoes the reconciliation through the statement end date (BG-237). */
export function undoReconciliation(accountId: string, statementEndDate: string): Promise<ReconciliationUndoResult> {
  return api<ReconciliationUndoResult>(`/reconcile/accounts/${accountId}/undo`, {
    method: 'POST',
    body: { statementEndDate },
  });
}

/** Cents are integers, so the live difference can never drift by a floating-point cent. */
export function toCents(value: number): number {
  return Math.round(value * 100);
}

/** $1,234.56, with a minus sign for negatives — the same shape the ledger screen shows. */
export function formatMoney(cents: number): string {
  const negative = cents < 0;
  const abs = Math.abs(cents);
  const dollars = Math.floor(abs / 100).toLocaleString('en-US');
  const frac = String(abs % 100).padStart(2, '0');
  const body = `$${dollars}.${frac}`;
  return negative ? `\u2212${body}` : body;
}

/** Text the owner typed into a money box. Null when it is not an amount with at most 2 decimals. */
export function parseMoneyInput(text: string): number | null {
  const trimmed = text.trim();
  if (!trimmed) return null;
  const cleaned = trimmed.replace(/[$,]/g, '').replace(/^\u2212/, '-');
  if (!/^-?\d+(\.\d{1,2})?$/.test(cleaned)) return null;
  return Math.round(Number(cleaned) * 100) / 100;
}

/** A real calendar date in ISO form, or null. The date input sends yyyy-mm-dd. */
export function parseIsoDate(text: string): string | null {
  const trimmed = text.trim();
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(trimmed);
  if (!match) return null;
  const year = Number(match[1]);
  const month = Number(match[2]) - 1;
  const day = Number(match[3]);
  const check = new Date(Date.UTC(year, month, day));
  if (check.getUTCFullYear() !== year || check.getUTCMonth() !== month || check.getUTCDate() !== day) return null;
  return trimmed;
}
