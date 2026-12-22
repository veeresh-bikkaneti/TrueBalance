import { useEffect, useState } from 'react';
import { loadSiteData, type Loaded } from '../data/loadSite';
import missionRaw from '../content/mission.json';
import type { Mission } from '../data/stops';

export const mission = missionRaw as Mission;

/** One load per page view, shared by every part of the page that needs it. */
let cache: Promise<Loaded> | null = null;
export const loadOnce = () => (cache ??= loadSiteData());

export function useSiteData(): { data: Loaded | null; error: string | null } {
  const [state, setState] = useState<{ data: Loaded | null; error: string | null }>({ data: null, error: null });
  useEffect(() => {
    let live = true;
    loadOnce().then(
      (data) => live && setState({ data, error: null }),
      (cause) => live && setState({ data: null, error: cause instanceof Error ? cause.message : 'the data did not load' }),
    );
    return () => {
      live = false;
    };
  }, []);
  return state;
}
