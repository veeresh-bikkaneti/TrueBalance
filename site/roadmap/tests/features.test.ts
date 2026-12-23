import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { rollUp } from '../src/data/features';
import { parseBoard } from '../src/data/parseBacklog';
import type { Feature } from '../src/data/stops';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const real = parseBoard(read('../../../docs/backlog/backlog.md'));

/** A row in the board's own line format: `- [x] ID | Severity | Epic | Feature | Status | Seat | Gap | Evidence`. */
const row = (id: string, severity: string, done: boolean) =>
  `- [${done ? 'x' : ' '}] ${id} | ${severity} | E1 | F1 | ${done ? 'Done' : 'Ready'} | Seat | gap for ${id} | evidence`;
const boardOf = (lines: string[]) => parseBoard(lines.join('\n'));
const feature = (rows: string[]): Feature => ({ title: 'T', benefit: 'B', thumb: 'app', sign: 'S', rows });

describe('the works-today rule', () => {
  it('works when every FT row is done and no BG row is open at Must', () => {
    const board = boardOf([row('FT-001', 'Must', true), row('BG-001', 'Could', false)]);
    const [roll] = rollUp([feature(['FT-001', 'BG-001'])], board);
    expect(roll.works).toBe(true);
    expect(roll.status).toBe('Works today');
  });

  it('is coming while one FT row is still open', () => {
    const board = boardOf([row('FT-001', 'Must', true), row('FT-002', 'Must', false)]);
    const [roll] = rollUp([feature(['FT-001', 'FT-002'])], board);
    expect(roll.works).toBe(false);
    expect(roll.status).toBe('Coming');
  });

  it('is coming while an open BG row at Must is in the feature', () => {
    const board = boardOf([row('FT-001', 'Must', true), row('BG-001', 'Must', false)]);
    const [roll] = rollUp([feature(['FT-001', 'BG-001'])], board);
    expect(roll.works).toBe(false);
    expect(roll.status).toBe('Coming');
  });

  it('is coming when a row named by the feature is missing from the board', () => {
    const board = boardOf([row('FT-001', 'Must', true)]);
    expect(rollUp([feature(['FT-001', 'FT-999'])], board)[0].works).toBe(false);
  });

  it('counts done and total over the rows the feature names', () => {
    const board = boardOf([row('FT-001', 'Must', true), row('FT-002', 'Must', false)]);
    const [roll] = rollUp([feature(['FT-001', 'FT-002'])], board);
    expect(roll.done).toBe(1);
    expect(roll.total).toBe(2);
  });

  it('no longer returns the old complete flag', () => {
    const board = boardOf([row('FT-001', 'Must', true)]);
    expect(rollUp([feature(['FT-001'])], board)[0]).not.toHaveProperty('complete');
  });
});

describe('improving, the plain sentences for open rows', () => {
  it('uses the owner sentence for each open row, deduped', () => {
    const board = boardOf([row('FT-001', 'Must', false), row('BG-001', 'Could', false), row('BG-002', 'Could', false)]);
    const [roll] = rollUp(
      [feature(['FT-001', 'BG-001', 'BG-002'])],
      board,
      { 'FT-001': 'Sentence one.', 'BG-001': 'Sentence one.', 'BG-002': 'Sentence two.' },
    );
    expect(roll.improving).toEqual(['Sentence one.', 'Sentence two.']);
  });

  it('falls back to a plain sentence for an open row with no copy', () => {
    const board = boardOf([row('FT-001', 'Must', false)]);
    expect(rollUp([feature(['FT-001'])], board, {})[0].improving).toEqual(['Small fixes are still being made.']);
  });

  it('lists nothing for done rows', () => {
    const board = boardOf([row('FT-001', 'Must', true)]);
    expect(rollUp([feature(['FT-001'])], board, { 'FT-001': 'Never shown.' })[0].improving).toEqual([]);
  });
});

describe('the five features on the real board', () => {
  it('all come out Works today', () => {
    const rolls = rollUp(mission.worksToday as Feature[], real, mission.stillImproving);
    expect(rolls).toHaveLength(5);
    for (const roll of rolls) expect(roll.status, roll.title).toBe('Works today');
  });
});
