import { describe, expect, it } from 'vitest';
import { openGroups, progress } from '../src/data/boardChart';
import { parseBoard } from '../src/data/parseBacklog';

const row = (box: string, id: string, sev: string, status: string, evidence = 'x') =>
  `- [${box}] ${id} | ${sev} | E1 A | F1.1 B | ${status} | Seat | Gap | ${evidence}`;
const board = parseBoard(
  [
    row('x', 'BG-1', 'Must', 'Backlog'),
    row(' ', 'BG-2', 'Must', 'Done'),
    row(' ', 'BG-3', 'Must', 'Backlog'),
    row(' ', 'BG-4', 'Could', 'Ready'),
    row(' ', 'TD-1', 'Should', 'Backlog'),
    row(' ', 'TD-2', 'Should', 'Backlog', 'Plan: Later'),
    row(' ', 'FT-1', 'Could', 'In progress'),
  ].join('\n'),
);

describe('progress', () => {
  const counted = progress(board);
  it('counts the whole board: a checked box and a Done status are both done', () => {
    expect(counted.whole).toEqual({ done: 2, total: 7, percent: 29 });
  });
  it('leaves Plan: Later rows out of launch scope', () => {
    expect(counted.launch).toMatchObject({ done: 2, total: 6, percent: 33, left: 4 });
  });
  it('groups open work for buyers as Ship, Polish and After launch', () => {
    expect(openGroups(board)).toEqual([
      { label: 'Ship', total: 1 },
      { label: 'Polish', total: 3 },
      { label: 'After launch', total: 1 },
    ]);
  });
  it('stacks every open row by kind and severity, Later included', () => {
    expect(counted.open).toEqual([
      { kind: 'BG', label: 'Bugs', total: 2, stack: { Must: 1, Should: 0, Could: 1 } },
      { kind: 'TD', label: 'Tech debt', total: 2, stack: { Must: 0, Should: 2, Could: 0 } },
      { kind: 'FT', label: 'Features', total: 1, stack: { Must: 0, Should: 0, Could: 1 } },
    ]);
  });
});
