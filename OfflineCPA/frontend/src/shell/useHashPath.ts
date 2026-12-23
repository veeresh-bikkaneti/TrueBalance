import { useSyncExternalStore } from 'react';

const subscribe = (onChange: () => void) => {
  window.addEventListener('hashchange', onChange);
  return () => window.removeEventListener('hashchange', onChange);
};

/**
 * The path after `#`, without any query string. Hash routing never reaches the server,
 * so it needs no fallback there. A hash like `#/papers?fix=<id>` routes to `/papers`;
 * the screen reads its own query from `window.location.hash` (BG-227).
 */
export const useHashPath = () =>
  useSyncExternalStore(subscribe, () => (window.location.hash.slice(1) || '/').split('?')[0] || '/');
