import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, type Release } from '../src/data/parseBacklog';
import { deliverySentence, releaseKind, releaseLine, upcoming } from '../src/data/wording';
import { boardChart } from '../src/data/boardChart';
import { overall, type Mission } from '../src/data/stops';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const real = parseBoard(read('../../../docs/backlog/backlog.md'));
const m = mission as Mission;

const row = (id: string, done: boolean, later = false) =>
  `- [${done ? 'x' : ' '}] ${id} | Must | E1 | F1 | ${done ? 'Done' : 'Ready'} | Seat | gap | evidence${later ? ' · Plan: Later' : ''}`;

describe('releaseLine', () => {
  it('reads a published release with its date in words', () => {
    const r: Release = { version: '1.0.1', date: '2026-12-20', published: true };
    expect(releaseLine(r)).toBe('Released December 20, 2026');
  });

  it('says a built release is not yet published, never a date', () => {
    const r: Release = { version: '1.0.2', date: '2026-12-22', published: false };
    expect(releaseLine(r)).toBe('Built, not yet published');
  });
});

describe('releaseKind', () => {
  it('calls a patch version a small update', () => {
    expect(releaseKind('1.0.1')).toBe('Small update');
  });

  it('calls a version with no patch number a release', () => {
    expect(releaseKind('1.0.0')).toBe('Release');
    expect(releaseKind('0.1.0')).toBe('Release');
  });
});

describe('deliverySentence', () => {
  it('states the planned percent and the all-rows percent from the board', () => {
    const board = parseBoard([row('FT-001', true), row('FT-002', false), row('BG-001', true, true), row('BG-002', false, true)].join('\n'));
    const chart = boardChart(board);
    const all = overall(board);
    expect(deliverySentence(board)).toBe(
      `${chart.delivery.percent}% of the work planned for now is done. Work parked for later is left out; with it, the figure is ${all.percent}%.`,
    );
  });

  it('reads the real board numbers, not typed ones', () => {
    const sentence = deliverySentence(real);
    expect(sentence).toContain(`${boardChart(real).delivery.percent}% of the work planned for now is done.`);
    expect(sentence).toContain(`the figure is ${overall(real).percent}%.`);
  });
});

describe('upcoming, the waves still to do, in plain words', () => {
  const board = parseBoard(
    [
      '| Wave | Chunk | Tickets | Done / total |',
      '| Now | Shipped | every Done row on this board | 1 / 2 |',
      '| Wave 1 (parallel) | A chunk | FT-001 | 1 / 1 |',
      '| Wave 2 (parallel) | B chunk | FT-002, FT-003 | 0 / 2 |',
      '| Wave 3 (in order) | C chunk | FT-004 | 0 / 1 |',
      '| Every wave | QA | — | — |',
      row('FT-001', true),
      row('FT-002', false),
      row('FT-003', false),
      row('FT-004', false),
    ].join('\n'),
  );
  const copy: Pick<Mission, 'waveGoals' | 'waveDetails'> = {
    waveGoals: { 'Wave 2 (parallel)': 'Books, complete.' },
    waveDetails: { 'Wave 2 (parallel)': 'Reports and the vault.' },
  };

  it('skips Now, Every wave and any wave whose tickets are all done', () => {
    expect(upcoming(board, copy).map((wave) => wave.wave)).toEqual(['Wave 2 (parallel)', 'Wave 3 (in order)']);
  });

  it('takes the goal and detail from the owner copy, with the fallbacks for a wave with none', () => {
    const [second, third] = upcoming(board, copy);
    expect(second).toEqual({
      wave: 'Wave 2 (parallel)',
      goal: 'Books, complete.',
      detail: 'Reports and the vault.',
      tickets: ['FT-002', 'FT-003'],
      done: 0,
      total: 2,
    });
    expect(third.goal).toBe('More work is planned here.');
    expect(third.detail).toBe('');
  });

  it('keeps the wave word and tickets for Tech view only, counted from the board', () => {
    expect(upcoming(board, copy)[1]).toMatchObject({ wave: 'Wave 3 (in order)', tickets: ['FT-004'], done: 0, total: 1 });
  });

  it('lists the real board waves without Now or Every wave', () => {
    const names = upcoming(real, m).map((wave) => wave.wave);
    expect(names).not.toContain('Now');
    expect(names).not.toContain('Every wave');
  });
});
