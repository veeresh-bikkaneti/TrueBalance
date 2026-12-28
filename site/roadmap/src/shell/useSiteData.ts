import { useEffect, useState } from 'react';
import { dropSiteCache, loadSiteData, rateLimitResetAt, type Io, type Loaded } from '../data/loadSite';
import missionRaw from '../content/mission.json';
import type { Mission } from '../data/stops';

export const mission = missionRaw as Mission;

/** One load per page view, shared by every part of the page that needs it. */
let cache: Promise<Loaded> | null = null;
let currentData: Loaded | null = null;
let currentError: string | null = null;
let inFlightRefresh: Promise<void> | null = null;
const listeners = new Set<() => void>();

const notify = () => {
  for (const listener of listeners) listener();
};

export const loadOnce = () =>
  (cache ??= loadSiteData().then((data) => {
    currentData = data;
    currentError = null;
    notify();
    return data;
  }));

/** Drop cached data entries (never tb.ratelimit), reload via loadSiteData, and re-render subscribers. */
export function refreshSiteData(io?: Io): Promise<void> {
  if (inFlightRefresh) return inFlightRefresh;
  if (rateLimitResetAt(io) !== null) return Promise.resolve();
  inFlightRefresh = (async () => {
    dropSiteCache(io);
    const fresh = await loadSiteData(io);
    if (currentData && fresh.boardSource.stale) {
      throw new Error('Could not refresh from GitHub.');
    }
    cache = Promise.resolve(fresh);
    currentData = fresh;
    currentError = null;
    notify();
  })().finally(() => {
    inFlightRefresh = null;
  });
  return inFlightRefresh;
}

export function resetSiteDataForTest(): void {
  cache = null;
  currentData = null;
  currentError = null;
  inFlightRefresh = null;
  listeners.clear();
}

export function useSiteData(): { data: Loaded | null; error: string | null } {
  const [state, setState] = useState<{ data: Loaded | null; error: string | null }>({
    data: currentData,
    error: currentError,
  });
  useEffect(() => {
    let live = true;
    const sync = () => {
      if (live) setState({ data: currentData, error: currentError });
    };
    listeners.add(sync);
    loadOnce().then(
      (data) => {
        if (!live) return;
        currentData = data;
        currentError = null;
        setState({ data, error: null });
      },
      (cause) => {
        if (!live) return;
        const message = cause instanceof Error ? cause.message : 'the data did not load';
        currentError = message;
        setState({ data: currentData, error: message });
      },
    );
    return () => {
      live = false;
      listeners.delete(sync);
    };
  }, []);
  return state;
}
