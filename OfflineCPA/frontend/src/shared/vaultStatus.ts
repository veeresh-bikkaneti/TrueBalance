import { api } from './api';

/** Whether the books have a passphrase, and whether that passphrase is open in this process. */
export interface VaultStatus {
  created: boolean;
  unlocked: boolean;
  /** True while an interrupted restore's roll back has not finished; setup is refused then. */
  rollbackIncomplete: boolean;
  /** False until the first status read resolves. */
  loaded: boolean;
  /** True while a finished restore still shows its receipt: the books are locked, but the shell waits to move the person. */
  keepScreen?: boolean;
}

const locked: VaultStatus = { created: false, unlocked: false, rollbackIncomplete: false, loaded: false };

let status: VaultStatus = locked;
let loaded = false;
let generation = 0;
let inflight: Promise<void> | null = null;
const listeners = new Set<() => void>();

/** The last status. Locked until a read succeeds, including while the first read is still out. */
export function getVaultStatus(): VaultStatus {
  return status;
}

export function subscribeVaultStatus(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function emit(next: VaultStatus) {
  status = next;
  loaded = true;
  for (const listener of listeners) listener();
}

/** Reads status once. Later calls wait for that read instead of starting another. */
export function loadVaultStatus(): Promise<void> {
  if (loaded) return Promise.resolve();
  inflight ??= track(refreshVaultStatus());
  return inflight;
}

function track(run: Promise<void>): Promise<void> {
  const tracked = run.finally(() => {
    if (inflight === tracked) inflight = null;
  });
  return tracked;
}

/** Reads status again. A vault call uses this so the seal matches the books. */
export function refreshVaultStatus(options: { keepScreen?: boolean } = {}): Promise<void> {
  const ticket = ++generation;
  return api<VaultStatus>('/vault/status')
    .then((next) => {
      if (ticket === generation) emit({ created: next.created, unlocked: next.unlocked, rollbackIncomplete: next.rollbackIncomplete ?? false, loaded: true, keepScreen: options.keepScreen ?? false });
    })
    .catch(() => {
      // A failed read leaves the last state. The seal stays locked until a read works.
    });
}

/** Drops the cached status. Screen tests call this so one file cannot leak into the next. */
export function resetVaultStatusForTests(): void {
  generation += 1;
  status = locked;
  loaded = false;
  inflight = null;
  listeners.clear();
}
