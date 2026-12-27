import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases, type Release } from '../src/data/parseBacklog';
import { buildStops, destinationOf, overall, type Mission } from '../src/data/stops';
import { releaseKind, releaseLine, upcoming } from '../src/data/wording';
import { rollUp } from '../src/data/features';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases = parseReleases(read('../../../CHANGELOG.md'));
const stops = buildStops(board, mission as Mission, releases, new Date('2026-12-22T00:00:00Z'));

const ticketId = /\b(?:FT|BG|TD)-\d+\b/;
const rowCount = /\b\d+ \/ \d+\b/;
const visible = (stop: (typeof stops)[number]) =>
  [stop.eyebrow, stop.title, stop.body, stop.sign, stop.releaseLine ?? ''].join(' ');

describe('the road, in the order the owner told', () => {
  it('walks values and mission, what works today, milestones, what is next, vision, destination', () => {
    const kinds = stops.map((stop) => stop.kind);
    expect(kinds[0]).toBe('mission');
    expect(kinds.indexOf('today')).toBe(mission.values.length + 2);
    expect(kinds.indexOf('milestone')).toBe(mission.values.length + 2 + mission.worksToday.length);
    expect(kinds[kinds.length - 2]).toBe('vision');
    expect(kinds[kinds.length - 1]).toBe('destination');
  });

  it('places the audience stop right after the values', () => {
    const kinds = stops.map((stop) => stop.kind);
    expect(kinds[mission.values.length + 1]).toBe('audience');
    expect(stops[mission.values.length + 1]).toMatchObject({ eyebrow: mission.audience.eyebrow, title: mission.audience.title });
  });

  it('tells every feature that works today in plain words, with a benefit', () => {
    const today = stops.filter((stop) => stop.kind === 'today');
    expect(today.map((stop) => stop.title)).toEqual(mission.worksToday.map((feature) => feature.title));
    for (const stop of today) {
      expect(stop.body.length, `${stop.id} needs a benefit line`).toBeGreaterThan(10);
    }
  });

  it('makes each release a milestone: its kind, its release line, and what it brought, oldest first', () => {
    const milestones = stops.filter((stop) => stop.kind === 'milestone');
    const ordered = releases.slice().sort((a, b) => (a.date < b.date ? -1 : 1));
    expect(milestones.map((stop) => stop.title)).toEqual(ordered.map((release) => `Version ${release.version}`));
    for (const [i, stop] of milestones.entries()) {
      expect(stop.eyebrow).toBe(releaseKind(ordered[i].version));
      expect(stop.releaseLine).toBe(releaseLine(ordered[i]));
      expect(stop.body, `${stop.id} needs what the release brought`).toBeTruthy();
    }
  });

  it('words the upcoming waves as goals, never as chunks with counts', () => {
    const next = stops.filter((stop) => stop.kind === 'next');
    // One stop per wave that still has open rows; the count falls as the board closes.
    expect(next.length).toBeGreaterThan(0);
    expect(next).toHaveLength(upcoming(board, mission as Mission).length);
    for (const stop of next) {
      expect(visible(stop)).not.toMatch(ticketId);
      expect(visible(stop)).not.toMatch(rowCount);
    }
  });

  it('never shows a ticket id, an FT- number or a row count anywhere on the road', () => {
    for (const stop of stops) expect(visible(stop), stop.id).not.toMatch(ticketId);
    for (const stop of stops) expect(visible(stop), stop.id).not.toMatch(rowCount);
  });

  it('ends at the destination, which is the last stop and not the vision', () => {
    const last = stops[stops.length - 1];
    expect(last.kind).toBe('destination');
    expect(last.title).toBe(mission.targetLabel);
  });
});

describe('the final destination', () => {
  it('shows Date to be set while the field is empty, and never invents a date', () => {
    const last = stops[stops.length - 1];
    expect(last.destination?.dateLine).toBe('Date to be set');
  });

  it('shows Tentative and the date once the owner sets one', () => {
    const dated = { ...mission, targetDate: '2027-03-31' } as Mission;
    const target = destinationOf(dated, board, releases, new Date('2026-12-22T00:00:00Z'));
    expect(target.dateLine).toBe('Tentative: March 31, 2027');
  });

  it('shows the target label next to the date', () => {
    const target = destinationOf(mission as Mission, board, releases, new Date('2026-12-22T00:00:00Z'));
    expect(target.label).toBe(mission.targetLabel);
  });

  it('adds a forecast from the current pace, labelled as a forecast', () => {
    const target = destinationOf(mission as Mission, board, releases, new Date('2026-12-22T00:00:00Z'));
    expect(target.forecast).toMatch(/^Forecast from current pace: around \w+ \d{4}\. A forecast, not a promise\.$/);
  });

  it('gives no forecast when nothing is done or no release carries a date', () => {
    const empty = { ...board, done: 0 };
    expect(destinationOf(mission as Mission, empty, releases, new Date()).forecast).toBeNull();
    const undated: Release[] = releases.map((release) => ({ ...release, date: '' }));
    expect(destinationOf(mission as Mission, board, undated, new Date()).forecast).toBeNull();
  });

  it('shows a date the owner wrote in words exactly as written', () => {
    const free = { ...mission, targetDate: 'Spring 2027' } as Mission;
    const target = destinationOf(free, board, releases, new Date());
    expect(target.dateLine).toBe('Tentative: Spring 2027');
  });
});

describe('the tech view keeps the detail the road hides', () => {
  it('still reports the same percentage the counts give', () => {
    expect(overall(board).percent).toBe(Math.round((board.done / board.total) * 100));
  });

  it('still carries every board row, so the plates can return in Tech view', () => {
    expect(board.rows.length).toBeGreaterThan(0);
    for (const row of board.rows) expect(board.byId.get(row.id)?.done).toBe(row.done);
  });
});

describe('the feature and wave stops', () => {
  it('give each feature stop the works-based eyebrow and the rows still to improve', () => {
    const rolls = rollUp(mission.worksToday, board, mission.stillImproving);
    const today = stops.filter((stop) => stop.kind === 'today');
    for (const [i, stop] of today.entries()) {
      expect(stop.eyebrow).toBe(rolls[i].status);
      expect(stop.improving).toEqual(rolls[i].improving);
    }
  });

  it('shows only the waves still open as the next stops', () => {
    const next = stops.filter((stop) => stop.kind === 'next');
    expect(next.length).toBeGreaterThanOrEqual(1);
    for (const stop of next) expect(stop.done).toBeLessThan(stop.total ?? 0);
  });
});

describe('the destination stop', () => {
  it('is not reached, and its sign is the date line', () => {
    const last = stops[stops.length - 1];
    expect(last.destination?.reached).toBe(false);
    expect(last.sign).toBe(last.destination?.dateLine);
  });
});
