/**
 * Where the mascot is on the road, and which stop it is reading.
 * Plain module state, not React context: the scene reads it every frame inside the canvas,
 * and the page shell subscribes to the one thing it needs to re-render (the stop index).
 */

export type Snapshot = { index: number; settled: boolean };

let stops: number[] = [];
let progress = 0;
let target = 0;
let goal = 0;
let idle = 1;
let index = 0;
let settled = true;
let snap: Snapshot = { index: 0, settled: true };
let celebrationPending = false;
let hidden: ReadonlySet<number> = new Set();
const listeners = new Set<() => void>();

export function nearestStop(list: number[], value: number): number {
  let best = 0;
  for (let i = 1; i < list.length; i += 1) {
    if (Math.abs(list[i] - value) < Math.abs(list[best] - value)) best = i;
  }
  return best;
}

function notify() {
  if (snap.index === index && snap.settled === settled) return;
  snap = { index, settled };
  listeners.forEach((fn) => fn());
}

export const walk = {
  get progress() {
    return progress;
  },
  get target() {
    return target;
  },
  get index() {
    return index;
  },
  /** The stop the walker is heading to (the one a Next press steps from). */
  get goalIndex() {
    return goal;
  },
  get settled() {
    return settled;
  },
  /** 0 while walking freely, 1 once it has stopped at a stop to read. */
  get reading() {
    return settled && idle > 0.3 ? 1 : 0;
  },
  setStops(list: number[]) {
    stops = list;
  },
  subscribe(fn: () => void) {
    listeners.add(fn);
    return () => listeners.delete(fn);
  },
  snapshot() {
    return snap;
  },
  /** Walk to a stop by its index (clamped to the road). The mascot eases toward it. */
  jumpTo(i: number) {
    if (!stops.length) return;
    goal = Math.min(stops.length - 1, Math.max(0, i));
    target = stops[goal];
    idle = 0;
    settled = false;
    notify();
  },
  /** One stop forward or back from the stop being walked to, so quick presses add up. */
  stepBy(delta: number) {
    walk.jumpTo(goal + delta);
  },
  /** Signs to hide while the walker reads one: set by the scene each frame, empty while walking. */
  get hidden() {
    return hidden;
  },
  setHidden(next: ReadonlySet<number>) {
    hidden = next;
  },
  /** Ask for a confetti burst at the destination (the replay button). Plays once. */
  celebrate() {
    celebrationPending = true;
  },
  /** The scene consumes this once per arrival: true means "fire the confetti now". */
  consumeCelebration(): boolean {
    if (!celebrationPending) return false;
    celebrationPending = false;
    return true;
  },
  /** One frame. Returns how fast the mascot is moving in road fractions per second. */
  tick(dt: number) {
    const step = Math.min(dt, 0.1);
    idle += step;
    if (!stops.length) return 0;
    // Left alone, drift to the nearest stop so every section gets read.
    if (idle > 0.3) target = stops[nearestStop(stops, target)];
    const before = progress;
    progress += (target - progress) * (1 - Math.exp(-4.2 * step));
    // The final snap is the arrival, not a burst of speed: counting it as motion made
    // `settled` flicker false for one frame and re-armed the celebration.
    const snapped = Math.abs(target - progress) < 0.0005;
    if (snapped) progress = target;
    const speed = snapped ? 0 : Math.abs(progress - before) / Math.max(step, 1e-3);
    const here = nearestStop(stops, progress);
    const at = Math.abs(progress - stops[here]) < 0.004;
    const wasSettled = settled;
    settled = at && speed < 0.02;
    if (settled && idle > 0.3) index = here;
    // Arriving at the final stop for the first time arms the celebration.
    if (settled && !wasSettled && here === stops.length - 1) {
      celebrationPending = true;
    }
    notify();
    return speed;
  },
};
