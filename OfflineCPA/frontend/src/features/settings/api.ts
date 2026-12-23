import { api, ApiError } from '../../shared/api';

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

/* ---- Purge originals (Settings > Purge, BG-010) ---- */

/** One ledger period as GET /api/ledger/periods returns it. */
export interface PeriodRow {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  isLocked: boolean;
}

/** One original the purge leaves alone, and the plain reason why. */
export interface RefusedOriginal {
  documentId: string;
  fileName: string;
  reason: string;
}

/** The purge route's answer, for the preview (confirm: false) and the purge itself alike. */
export interface PurgeResult {
  purged: boolean;
  deleted: number;
  warning: string;
  year: number | null;
  count: number;
  refused: RefusedOriginal[] | null;
  lockedYears: number[] | null;
}

/**
 * BG-010: the years whose books are locked, oldest first. No route lists them directly, so they
 * are derived from GET /api/ledger/periods exactly like the backend's GetLockedYears does: every
 * year a locked period touches, its start year through its end year.
 */
export async function listLockedYears(): Promise<number[]> {
  const periods = await api<PeriodRow[]>('/ledger/periods');
  const years = new Set<number>();
  for (const period of periods) {
    if (!period.isLocked) continue;
    const from = Number(period.startDate.slice(0, 4));
    const to = Number(period.endDate.slice(0, 4));
    for (let year = from; year <= to; year += 1) {
      years.add(year);
    }
  }
  return [...years].sort((a, b) => a - b);
}

/** The purge itself. Refusals come back as { error } and surface as the server's plain sentence. */
export function purgeOriginals(year: number): Promise<PurgeResult> {
  return api<PurgeResult>('/vault/purge-originals', { method: 'POST', body: { year, confirm: true } });
}

/**
 * The preview: what purging the year would delete, and what stays linked. The route answers a
 * preview with the result body and a 400 status (nothing was purged), not with { error }, so the
 * shared api() helper cannot read it — the same situation as shared/backups.ts's raw download,
 * which also fetches directly. The body, not the status, carries the answer; an { error } body
 * still throws the server's plain sentence.
 */
export async function previewPurgeOriginals(year: number): Promise<PurgeResult> {
  const base = import.meta.env.VITE_API_URL || '/api';
  const headers: Record<string, string> = { 'Content-Type': 'application/json' };
  const token = document.querySelector<HTMLMetaElement>('meta[name="tb-token"]')?.content ?? '';
  if (token) {
    headers['X-TrueBalance-Token'] = token;
  }

  const response = await fetch(`${base}/vault/purge-originals`, {
    method: 'POST',
    headers,
    body: JSON.stringify({ year, confirm: false }),
  });
  const text = await response.text();
  let data: unknown;
  try {
    data = text ? JSON.parse(text) : undefined;
  } catch {
    data = undefined;
  }

  const serverText = (data as { error?: unknown } | null | undefined)?.error;
  if (typeof serverText === 'string') {
    throw new ApiError(serverText, response.status);
  }
  const result = data as Partial<PurgeResult> | null | undefined;
  if (result && typeof result.purged === 'boolean' && typeof result.count === 'number') {
    return result as PurgeResult;
  }
  throw new ApiError(`Request failed (${response.status})`, response.status);
}
