import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { DISPLAY_CAP, buildStops, overall, type Mission } from '../src/data/stops';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases = parseReleases(read('../../../CHANGELOG.md'));
const stops = buildStops(board, mission as Mission, releases);

describe('the road', () => {
  it('starts at the mission and ends at the vision', () => {
    expect(stops[0].kind).toBe('mission');
    expect(stops[0].title).toBe(mission.mission.title);
    expect(stops[stops.length - 1].kind).toBe('vision');
    expect(stops[stops.length - 1].title).toBe(mission.vision.title);
  });

  it('puts every value between the mission and the shipped stop', () => {
    const values = stops.filter((stop) => stop.kind === 'value');
    expect(values.length).toBe(mission.values.length);
    expect(stops.findIndex((stop) => stop.id === 'shipped')).toBe(values.length + 1);
  });

  it('carries one plate per ticket, with the state the board gives that ticket', () => {
    for (const stop of stops) {
      const ids = stop.plates.map((plate) => plate.id);
      expect(new Set(ids).size).toBe(ids.length);
      for (const plate of stop.plates) {
        expect(board.byId.get(plate.id)?.done ?? false).toBe(plate.done);
      }
      if (stop.total <= DISPLAY_CAP) expect(stop.plates.length).toBe(stop.total);
    }
  });

  it('shows the real counts for a wave chunk', () => {
    const chunk = board.chunks.find((entry) => entry.wave === 'Wave 1 (parallel)' && entry.total > 0)!;
    const stop = stops.find((entry) => entry.title === chunk.title)!;
    expect(stop).toBeTruthy();
    expect(stop.done).toBe(chunk.done);
    expect(stop.total).toBe(chunk.total);
    expect(stop.plates.filter((plate) => plate.done).length).toBe(chunk.done);
  });

  it('puts a QA gate after each wave and after no other group', () => {
    const waves = new Set(board.chunks.filter((chunk) => /^Wave \d/.test(chunk.wave)).map((chunk) => chunk.wave));
    expect(stops.filter((stop) => stop.kind === 'qa').length).toBe(waves.size);
  });

  it('reads the shipped stop from the board, not from a written count', () => {
    const shipped = stops.find((stop) => stop.id === 'shipped')!;
    expect(shipped.done).toBe(board.done);
    expect(shipped.total).toBe(board.total);
    for (const release of releases) expect(shipped.body).toContain(`v${release.version}`);
  });

  it('reports the same percentage the counts give', () => {
    expect(overall(board).percent).toBe(Math.round((board.done / board.total) * 100));
  });
});
