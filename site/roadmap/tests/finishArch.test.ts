import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { buildStops, type Mission, type Stop } from '../src/data/stops';
import { archVisible, celebrates } from '../src/scene/FinishArch';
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

describe('the destination celebrates only when the owner marks it reached (S11)', () => {
  const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
  const stops = buildStops(
    parseBoard(read('../../../docs/backlog/backlog.md')),
    mission as Mission,
    parseReleases(read('../../../CHANGELOG.md')),
  );
  const last = stops[stops.length - 1];

  const withReached = (reached: boolean): Stop => ({
    ...last,
    destination: { ...last.destination!, reached },
  });

  it('does not celebrate while the destination is not reached', () => {
    expect(celebrates(withReached(false))).toBe(false);
  });

  it('celebrates once the destination is reached', () => {
    expect(celebrates(withReached(true))).toBe(true);
  });

  it('never celebrates at an ordinary stop, even when the destination is reached', () => {
    const ordinary = stops.find((stop) => stop.kind === 'today')!;
    expect(celebrates(ordinary)).toBe(false);
  });

  it('draws the destination banner from its title and date line, never the word "delivered"', () => {
    expect(last.title).not.toMatch(/delivered/i);
    expect(last.sign).toMatch(/^(Date to be set|Tentative: )/);
    expect(last.sign).not.toMatch(/delivered/i);
  });
});
