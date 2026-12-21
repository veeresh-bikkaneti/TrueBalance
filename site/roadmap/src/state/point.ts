/**
 * The plate under the pointer, and where to put its label.
 * Kept outside React so hovering a plate never re-renders the scene.
 */

export type Pointed = { id: string; done: boolean; gap: string; x: number; y: number };

let current: Pointed | null = null;
const listeners = new Set<() => void>();

export const point = {
  get(): Pointed | null {
    return current;
  },
  set(next: Omit<Pointed, 'x' | 'y'>, x: number, y: number) {
    current = { ...next, x, y };
    listeners.forEach((fn) => fn());
  },
  clear() {
    if (!current) return;
    current = null;
    listeners.forEach((fn) => fn());
  },
  subscribe(fn: () => void) {
    listeners.add(fn);
    return () => listeners.delete(fn);
  },
  snapshot() {
    return current;
  },
};
