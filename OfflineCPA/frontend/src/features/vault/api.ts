import { api } from '../../shared/api';
import { refreshVaultStatus } from '../../shared/vaultStatus';

export interface RecoveryResult {
  unlocked: boolean;
  plainFilesEncrypted: number;
  makeNewCode: boolean;
}

/** The sentence the server sends, with the clock moved as the wait runs down. */
export function waitMessage(totalSeconds: number): string {
  const whole = Math.max(0, Math.floor(totalSeconds));
  const minutes = Math.floor(whole / 60);
  const seconds = whole % 60;
  return `That didn't match. After 3 wrong tries, each try waits longer. Try again in ${minutes}:${seconds.toString().padStart(2, '0')}.`;
}

/** Pulls the wait out of the error sentence. The shared client cannot see the Retry-After header. */
export function secondsInWait(message: string): number | null {
  const match = /Try again in (\d+):(\d{2})/.exec(message);
  if (!match) return null;
  return Number(match[1]) * 60 + Number(match[2]);
}

async function post<T>(path: string, body: unknown): Promise<T> {
  try {
    return await api<T>(path, { method: 'POST', body });
  } finally {
    await refreshVaultStatus();
  }
}

export function setupVault(passphrase: string): Promise<unknown> {
  return post('/vault/setup', { passphrase });
}

export function unlockVault(passphrase: string): Promise<unknown> {
  return post('/vault/unlock', { passphrase });
}

export function lockVault(): Promise<unknown> {
  return post('/vault/lock', {});
}

export function changePassphrase(currentPassphrase: string, newPassphrase: string): Promise<unknown> {
  return post('/vault/change-passphrase', { currentPassphrase, newPassphrase });
}

export function makeRecoveryCode(passphrase: string): Promise<{ recoveryCode: string }> {
  return post('/vault/recovery-code', { passphrase });
}

export function recoverVault(recoveryCode: string, newPassphrase: string): Promise<RecoveryResult> {
  return post('/vault/recover', { recoveryCode, newPassphrase });
}
