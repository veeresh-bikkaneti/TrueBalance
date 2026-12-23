import { describe, expect, it } from 'vitest';
import { archVisible } from '../src/scene/FinishArch';
import { walk } from '../src/state/walk';

// walk is plain module state; each test drives it through the public surface only,
// exactly like the celebration tests do.
const STOPS = [0, 0.2, 0.4, 0.6, 0.8, 1];

/** Walk to stop i and tick until the walker has settled there (at most ten seconds). */
const settleAt = (i: number) => {
  walk.jumpTo(i);
  for (let frame = 0; frame < 600 && !walk.settled; frame += 1) walk.tick(1 / 60);
  expect(walk.settled).toBe(true);
  expect(walk.index).toBe(i);
};

describe('the finish arch stays hidden until the last two stops (R8 Phase C)', () => {
  it('is hidden at every stop before count - 2 and visible at the last two', () => {
    const count = STOPS.length;
    walk.setStops(STOPS);
    for (let i = 0; i < count; i += 1) {
      settleAt(i);
      // The arch reads walk.index every frame; where the walker stands decides what shows.
      expect(archVisible(walk.index, count), `stop ${i} of ${count}`).toBe(i >= count - 2);
    }
  });

  it('boundary: hidden at count - 3, visible from count - 2 on', () => {
    expect(archVisible(0, 6)).toBe(false);
    expect(archVisible(3, 6)).toBe(false); // count - 3: a middle stop never shows the arch
    expect(archVisible(4, 6)).toBe(true); // count - 2
    expect(archVisible(5, 6)).toBe(true); // count - 1, the destination
  });

  it('never shows for a short road either: count - 2 is the first visible index', () => {
    expect(archVisible(0, 2)).toBe(true); // a two-stop road: both stops are the last two
    expect(archVisible(0, 3)).toBe(false);
    expect(archVisible(1, 3)).toBe(true);
  });
});
