import { useState } from 'react';

/** True only when the reader has not asked for reduced motion. */
export function usePrefersMotion(): boolean {
  const [allowed] = useState(() => {
    try {
      return typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: no-preference)').matches;
    } catch {
      return false;
    }
  });
  return allowed;
}
