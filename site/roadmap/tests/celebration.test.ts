import { describe, expect, it } from 'vitest';
import { walk } from '../src/state/walk';

// walk is plain module state; each test drives it through the public surface only.
const STOPS = [0, 0.25, 0.5, 0.75, 1];

/** Walk to stop i and tick until the walker has settled there (at most ten seconds). */
const settleAt = (i: number) => {
  walk.jumpTo(i);
  for (let frame = 0; frame < 600 && !walk.settled; frame += 1) walk.tick(1 / 60);
  expect(walk.settled).toBe(true);
  expect(walk.index).toBe(i);
};

describe('the celebration at the destination', () => {
  it('arms once when the walker first settles at the final stop, and plays once', () => {
    walk.setStops(STOPS);
    settleAt(STOPS.length - 1);
    expect(walk.consumeCelebration()).toBe(true);
    // The same visit never fires a second burst on its own.
    for (let frame = 0; frame < 60; frame += 1) walk.tick(1 / 60);
    expect(walk.consumeCelebration()).toBe(false);
  });

  it('re-arms on a later visit, and the replay button arms it on demand', () => {
    walk.setStops(STOPS);
    settleAt(0);
    walk.consumeCelebration(); // clear anything a previous test left pending
    settleAt(STOPS.length - 1);
    expect(walk.consumeCelebration()).toBe(true);
    walk.celebrate(); // the panel's replay button
    expect(walk.consumeCelebration()).toBe(true);
    expect(walk.consumeCelebration()).toBe(false);
  });

  it('never arms at an ordinary stop', () => {
    walk.setStops(STOPS);
    settleAt(0);
    walk.consumeCelebration();
    settleAt(2);
    expect(walk.consumeCelebration()).toBe(false);
  });
});
