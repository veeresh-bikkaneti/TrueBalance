import { api, ApiError } from './api';

/* ---- Backups (Settings > Backups, and the Home reminder) ---- */

export interface BackupFileInfo {
  fileName: string;
  madeAtUtc: string;
  sizeBytes: number;
  entriesUpTo: number | null;
  checkStatus: 'Checked' | 'Damaged' | 'Not checked';
  checkedAtUtc: string | null;
  isSafetyCopy: boolean;
  usable: boolean;
}

export interface BackupStatus {
  folder: string;
  lastBackupAtUtc: string | null;
  reminderDays: number;
  remindAfterUtc: string | null;
  daysSinceBackup: number;
  reminderDue: boolean;
  lockedPeriodPending: string | null;
  sameVolumeAsBooks: boolean;
  tipDismissed: boolean;
  passphraseChangedSinceBackup: boolean;
}

export interface PeriodLockInfo {
  name: string;
  startDate: string;
  endDate: string;
  isLocked: boolean;
  lockedAtUtc: string | null;
  total: number;
  periodId?: string;
}

export interface BackupBooksSummary {
  entries: number;
  lastEntryDate: string | null;
  documents: number;
  periods: PeriodLockInfo[];
  totalDebits: number;
  totalCredits: number;
  netIncome: number;
  entryIds: string[];
  documentNames: string[];
  periodAccounts?: { periodId: string; accountId: string; debitTotal: number }[];
  trips?: number;
  expenses?: number;
  vendors?: number;
  paymentLinks?: number;
  paperRecords?: number;
  accounts?: number;
}

export interface PeriodCompare {
  name: string;
  startDate: string;
  endDate: string;
  lockedInCurrent: boolean;
  lockedAtUtc: string | null;
  lockedInBackup: boolean;
  totalsSame: boolean;
}

export interface RestoreCompare {
  removedEntries: number;
  removedDocuments: number;
  returnedEntries: number;
  returnedDocuments: number;
  periods: PeriodCompare[];
  removedTrips?: number;
  removedExpenses?: number;
  removedVendors?: number;
  removedPaymentLinks?: number;
  removedPaperRecords?: number;
  removedAccounts?: number;
  touchesLockedPeriods?: boolean;
  lockedPeriodsToReopen?: string[];
}

export interface MakeBackupResult {
  fileName: string;
  sizeBytes: number;
  entriesUpTo: number;
  documents: number;
  madeAtUtc: string;
}

export interface OpenRestoreResult {
  restoreId: string;
  backup: BackupBooksSummary;
  current: BackupBooksSummary;
  compare: RestoreCompare;
  backupAppVersion: string;
  broughtUpToDate: boolean;
  backupMadeAtUtc: string;
  noBooksYet?: boolean;
}

export interface ConfirmRestoreResult {
  restoredTotalDebits: number;
  restoredTotalCredits: number;
  lockedPeriods: PeriodLockInfo[];
  safetyCopyFileName: string;
  broughtUpToDate: boolean;
  backupAppVersion: string;
  backupMadeAtUtc: string;
  restoredDebitBalances?: number;
  restoredCreditBalances?: number;
  restoredNetIncome?: number;
  reopenedLockedPeriods?: boolean;
  reopenedPeriodNames?: string[];
  noBooksYet?: boolean;
}

export const backupStatus = () => api<BackupStatus>('/backups/status');
export const listBackups = () => api<BackupFileInfo[]>('/backups');
export const makeBackup = () => api<MakeBackupResult>('/backups', { method: 'POST' });
export const setBackupFolder = (folder: string) =>
  api<{ folder: string }>('/backups/folder', { method: 'PUT', body: { folder } });
export const checkBackup = (fileName: string) =>
  api<BackupFileInfo>('/backups/check', { method: 'POST', body: { fileName } });
export const setBackupReminder = (days: number) =>
  api<{ days: number }>('/backups/reminder', { method: 'PUT', body: { days } });
export const snoozeBackupReminder = () =>
  api<{ remindAfterUtc: string }>('/backups/remind-tomorrow', { method: 'POST' });
export const dismissSecondCopyTip = (folder: string) =>
  api<{ dismissed: boolean }>('/backups/tip-dismissed', { method: 'POST', body: { folder } });
export const openRestore = (fileName: string, secret: string, recovery: boolean) =>
  api<OpenRestoreResult>('/backups/restore/open', { method: 'POST', body: { fileName, secret, recovery } });

/** Opens a backup by full path (a read-only USB stick works); used for restoring on a new computer. */
export const openRestoreFile = (path: string, secret: string, recovery: boolean) =>
  api<OpenRestoreResult>('/backups/restore/open-file', { method: 'POST', body: { path, secret, recovery } });

export const confirmRestore = (id: string, confirmation: string, unlockConfirmation: string | null, reason: string | null) =>
  api<ConfirmRestoreResult>(`/backups/restore/${id}/confirm`, { method: 'POST', body: { confirmation, unlockConfirmation, reason } });

/**
 * These two routes still answer with the raw file bytes, not the { savedTo, fileName }
 * JSON the export routes return. Fetch directly and save the bytes through a temporary
 * link: the desktop host's download handler shows the save dialog, a plain browser uses
 * its own downloads folder.
 */
export async function downloadRawFile(path: string, fileName: string): Promise<void> {
  const base = import.meta.env.VITE_API_URL || '/api';
  const headers: Record<string, string> = {};
  const token = document.querySelector<HTMLMetaElement>('meta[name="tb-token"]')?.content ?? '';
  if (token) {
    headers['X-TrueBalance-Token'] = token;
  }

  const response = await fetch(`${base}${path}`, { headers });
  if (!response.ok) {
    let message = `Request failed (${response.status})`;
    try {
      const data = (await response.json()) as { error?: unknown } | null;
      if (typeof data?.error === 'string') message = data.error;
    } catch {
      // keep the status-based message
    }
    throw new ApiError(message, response.status);
  }

  const url = URL.createObjectURL(await response.blob());
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 60000);
}

/** The calendar reminder file, saved locally through the same guarded call as every other API request. */
export async function downloadReminderIcs(): Promise<void> {
  await downloadRawFile('/backups/reminder.ics', 'TrueBalance-backup-reminder.ics');
}

/** The CSV of entries a restore would remove, for re-entering them later. */
export async function downloadRemovedEntries(restoreId: string): Promise<void> {
  await downloadRawFile(`/backups/restore/${restoreId}/removed-entries.csv`, 'removed-entries.csv');
}
