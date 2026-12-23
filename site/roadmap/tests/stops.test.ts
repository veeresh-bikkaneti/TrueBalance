import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases, type Release } from '../src/data/parseBacklog';
import { buildStops, destinationOf, overall, plain, prettyDate, type Mission } from '../src/data/stops';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases = parseReleases(read('../../../CHANGELOG.md'));
const stops = buildStops(board, mission as Mission, releases, new Date('2026-12-22T00:00:00Z'));

const ticketId = /\b(?:FT|BG|TD)-\d+\b/;
const rowCount = /\b\d+ \/ \d+\b/;
const visible = (stop: (typeof stops)[number]) =>
  [stop.eyebrow, stop.title, stop.body, stop.date ?? ''].join(' ');

describe('the road, in the order the owner told', () => {
  it('walks values and mission, what works today, milestones, what is next, vision, destination', () => {
    const kinds = stops.map((stop) => stop.kind);
    expect(kinds[0]).toBe('mission');
    expect(kinds.indexOf('today')).toBe(mission.values.length + 1);
    expect(kinds.indexOf('milestone')).toBe(mission.values.length + 1 + mission.worksToday.length);
    expect(kinds[kinds.length - 2]).toBe('vision');
    expect(kinds[kinds.length - 1]).toBe('destination');
  });

  it('tells every feature that works today in plain words, with a benefit and a thumbnail', () => {
    const today = stops.filter((stop) => stop.kind === 'today');
    expect(today.map((stop) => stop.title)).toEqual(mission.worksToday.map((feature) => feature.title));
    for (const stop of today) {
      expect(stop.body.length, `${stop.id} needs a benefit line`).toBeGreaterThan(10);
      expect(stop.thumb, `${stop.id} needs a thumbnail`).toBeTruthy();
    }
  });

  it('makes each release a big milestone with its real date and what it brought, oldest first', () => {
    const milestones = stops.filter((stop) => stop.kind === 'milestone');
    const ordered = releases.slice().sort((a, b) => (a.date < b.date ? -1 : 1));
    expect(milestones.map((stop) => stop.title)).toEqual(ordered.map((release) => `Version ${release.version}`));
    for (const [i, stop] of milestones.entries()) {
      if (ordered[i].date) expect(stop.date).toBe(prettyDate(ordered[i].date));
      expect(stop.body, `${stop.id} needs what the release brought`).toBeTruthy();
    }
  });

  it('words the upcoming waves as goals, never as chunks with counts', () => {
    const next = stops.filter((stop) => stop.kind === 'next');
    expect(next.length).toBeGreaterThanOrEqual(3);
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

describe('plain(), the plan-note stripper (R8 Phase C)', () => {
  it('strips the chunk number and every ticket id from a chunk title', () => {
    expect(plain('Chunk 4 books and reports')).toBe('books and reports');
    expect(plain('Chunk 1 v1.0.2 polish and tidy')).toBe('v1.0.2 polish and tidy');
    expect(plain('Chunk 2 Schedule C complete (BG-125 checked against IRS sources by the CPA seat)')).toBe(
      'Schedule C complete ( checked against IRS sources by the CPA seat)',
    );
    expect(plain('TD-080 receipts index, BG-225 and FT-012')).toBe('receipts index, and');
  });

  it("strips the sequencing words: mockup, build, owner's OK, before/after the ...", () => {
    expect(plain('mockup before the chunk 2 build')).toBe('');
    expect(plain("after the mockup and the owner's OK")).toBe('');
    expect(plain('Publish the mockup, before the chunk 2 build')).toBe('Publish the');
  });

  it('leaves a plain user goal word for word', () => {
    expect(plain('Reconcile to a statement')).toBe('Reconcile to a statement');
    expect(plain('Paper cards that read at a glance')).toBe('Paper cards that read at a glance');
  });

  it('leaves no plan-note word in any what-is-next line on the real board', () => {
    const planNote = /\b(TD|BG|FT)-\d+|tickets done|mockup|chunk|owner's OK/i;
    const next = stops.filter((stop) => stop.kind === 'next');
    expect(next.length).toBeGreaterThan(0);
    for (const stop of next) expect(visible(stop), stop.id).not.toMatch(planNote);
  });
});
