import { api, ApiError } from '../../shared/api';

export { ApiError };

export function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

export interface ImportBatch {
  id: string;
  extension: string;
  status: 'queued' | 'staged' | 'failed';
  failureReason?: string | null;
  createdAtUtc?: string;
  /** BG-192: the source paper's file name, so two same-extension batches read apart. */
  sourceName?: string | null;
  /** BG-209: a discarded batch comes back as Queued with a reset count, so the list can say so. */
  resetCount?: number;
  /** BG-303: lines still waiting for a person. */
  waiting?: number;
  lastResetAtUtc?: string | null;
}

export interface AccountBalance {
  accountId: string;
  code: string;
  name: string;
  balance?: number;
  type?: string;
  isActive?: boolean;
  accountKind?: string | null;
}

export interface StagedRow {
  id: string;
  rowNumber: number;
  bankAccountId?: string;
  date: string;
  description: string;
  amount: number;
  balance: number | null;
  status: 'pending' | 'duplicate' | 'posted' | 'discarded';
  isExperimental: boolean;
  balanceCheckFailed: boolean;
}

export interface SplitLine {
  categoryAccountId: string;
  amount: number;
  memo?: string | null;
}

export interface RowEnvelope {
  row: StagedRow;
  suggestedCategoryAccountId: string | null;
  /** Set by the server when two of your accounts are one transfer. */
  label?: string | null;
  splitLines?: SplitLine[];
  canPost?: boolean;
  /** Set when the other account's statement already put this money in the books. */
  bookedEntryId?: string | null;
  /** BG-236: set when an already-posted card expense holds this line, not another account's statement. */
  bookedFromExpense?: boolean;
  /** Set when this row is one side of a transfer the user matched or the server suggested. */
  pairRowId?: string | null;
  pairAccountId?: string | null;
}

export function matchRow(rowId: string, entryId: string) {
  return api<{ matched: boolean }>(`/imports/rows/${rowId}/match`, { method: 'POST', body: { entryId } });
}

export function unmatchRow(rowId: string, otherRowId: string) {
  return api<{ unmatched: boolean }>(`/imports/rows/${rowId}/unmatch`, { method: 'POST', body: { otherRowId } });
}

export type AmountLayout = 'signed' | 'signedReversed' | 'debitCredit' | 'indicator';
export type BalanceCheck = 'notAvailable' | 'passed' | 'failed';
export type BalanceMeaning = 'fromAccountType' | 'available' | 'owed';

export interface ProfileColumns {
  date: string;
  description: string;
  amount: string | null;
  debit: string | null;
  credit: string | null;
  balance: string | null;
  dateFormat: string | null;
  amountLayout: AmountLayout;
  debitsCarryMinus: boolean;
}

export interface LayoutBody {
  amountLayout: AmountLayout;
  debitsCarryMinus: boolean;
  /** Word and HTML files with two or more tables: the table the rows are read from. */
  tableIndex?: number;
}

/** A column the preview read, and what it is read as (for example `date` or `balance`). */
export interface ReadColumn {
  header: string;
  role: string;
}

export interface PreviewRow {
  date: string;
  description: string;
  direction: string;
  amount: number;
}

export interface LayoutPreview {
  layout: LayoutBody;
  balanceCheck: BalanceCheck;
  balanceBacksIt: boolean;
  rows: PreviewRow[];
  balanceMeaning?: BalanceMeaning;
  balanceMeaningNote?: string | null;
  /** Optional in the type: the API always sends them, older test doubles may not. */
  columns?: ReadColumn[];
  /** Headers in the file that the import does not read. Named on the confirm step, never dropped silently. */
  notImported?: string[];
  tableCount?: number;
  tableIndex?: number;
}

export function listBatches() {
  return api<ImportBatch[]>('/imports');
}

export function listBalances() {
  return api<AccountBalance[]>('/ledger/balances');
}

export function listAccounts() {
  return api<AccountBalance[]>('/ledger/accounts');
}

export function listRows(batchId: string) {
  return api<RowEnvelope[]>(`/imports/${batchId}/rows`);
}

/** The account's signed balance before `from`, taken from its register. */
export async function startingBalance(accountId: string, from: string): Promise<number> {
  return (await api<{ openingBalance: number }>(`/ledger/accounts/${accountId}/register?from=${from}`)).openingBalance;
}

/** Preview takes no bank name, so the name stays out of the URL. `tableIndex` picks a Word or HTML table. */
export function previewLayout(batchId: string, tableIndex?: number) {
  const query = tableIndex === undefined ? '' : `?tableIndex=${tableIndex}`;
  return api<LayoutPreview>(`/imports/${batchId}/layout-preview${query}`);
}

export function importBatch(batchId: string, body: { bankAccountId: string; bankName: string; layout: LayoutBody }) {
  return api<{ rows: number }>(`/imports/${batchId}/import`, { method: 'POST', body });
}

/** Posts one staged row. `vendorId` links the posted entry to a vendor for the 1099 summary; null posts without a link. */
export function postRow(
  rowId: string,
  body: { categoryAccountId: string; allowDuplicate: boolean; reviewed: boolean; vendorId: string | null; allowSecondTransfer?: boolean; splitLines?: SplitLine[] },
) {
  return api<{ id: string }>(`/imports/rows/${rowId}/post`, { method: 'POST', body });
}

export function discardBatch(batchId: string) {
  return api<{ discarded: number }>(`/imports/${batchId}/discard`, { method: 'POST' });
}

/** BG-244: whether a staged paper batch's single Amount column carries no signs, and the way every row reads. */
export interface StagedDirection {
  applies: boolean;
  direction: string | null;
}

export function getStagedDirection(batchId: string) {
  return api<StagedDirection>(`/imports/${batchId}/amount-direction`);
}

/** BG-244: applies the direction pick to the staged rows; 'kept' confirms the signs as they are. */
export function applyStagedDirection(batchId: string, choice: 'out' | 'in' | 'kept') {
  return api<{ rows: number }>(`/imports/${batchId}/amount-direction`, { method: 'POST', body: { choice } });
}
