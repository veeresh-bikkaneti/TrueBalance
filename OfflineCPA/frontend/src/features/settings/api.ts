import { api } from '../../shared/api';

/** One gate attempt from the append-only log. Only the sanitized adapter name and host are stored, never a path, query or full URL. */
export interface NetworkAttempt {
  /** UTC timestamp, shown on screen in local time. */
  occurredAtUtc: string;
  /** What tried, the sanitized adapter name. */
  adapter: string;
  /** Where it tried to go, the host only. */
  host: string;
  result: 'Blocked' | 'Allowed';
}

export interface NetworkAttempts {
  /** Newest first. */
  attempts: NetworkAttempt[];
  blockedCount: number;
  allowedCount: number;
}

/** Read-only list of every network attempt the gate recorded, newest first. At most 1000 rows. */
export function listNetworkAttempts(take = 200): Promise<NetworkAttempts> {
  return api<NetworkAttempts>(`/network/attempts?take=${take}`);
}

export { backupStatus, snoozeBackupReminder, listBackups, makeBackup, setBackupFolder, checkBackup, setBackupReminder, dismissSecondCopyTip, openRestore, openRestoreFile, confirmRestore, downloadReminderIcs, downloadRemovedEntries } from '../../shared/backups';
export type { BackupFileInfo, BackupStatus, PeriodLockInfo, BackupBooksSummary, PeriodCompare, RestoreCompare, MakeBackupResult, OpenRestoreResult, ConfirmRestoreResult } from '../../shared/backups';
