import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const boardPath = '../../../docs/backlog/backlog.md';
const board = parseBoard(read(boardPath));

describe('the board', () => {
  it('reads a row per ticket, with its status and its gap line', () => {
    expect(board.rows.length).toBeGreaterThan(200);
    const row = board.byId.get('BG-211');
    expect(row?.kind).toBe('BG');
    expect((row?.gap.length ?? 0)).toBeGreaterThan(10);
  });

  it('counts a row as done exactly when its box is checked or its status says Done', () => {
    const lines = read(boardPath).split(/\r?\n/);
    expect(board.done).toBeLessThan(board.rows.length);
    for (const row of board.rows) {
      const line = lines.find((entry) => /^- \[[ xX]\] /.test(entry) && entry.slice(6).startsWith(`${row.id} `))!;
      const byBox = line.startsWith('- [x]') || line.startsWith('- [X]');
      const byStatus = line.includes('| Done |');
      expect(`${row.id} ${row.done}`).toBe(`${row.id} ${byBox || byStatus}`);
    }
  });

  it('gives every ticket in the Roadmap table a row on the board', () => {
    const missing = board.chunks.flatMap((chunk) =>
      chunk.tickets.filter((id) => !board.byId.has(id)).map((id) => `${chunk.title}: ${id}`),
    );
    expect(missing).toEqual([]);
  });

  it('reads the published count in each Roadmap row the way the counts script would', () => {
    const published = new Map<string, string>();
    for (const line of read(boardPath).split(/\r?\n/)) {
      const cells = /^\|([^|]*)\|([^|]*)\|([^|]*)\|([^|]*)\|\s*$/.exec(line.trim());
      if (cells && /^\d+ \/ \d+$/.test(cells[4].trim())) published.set(cells[2].trim(), cells[4].trim());
    }
    for (const chunk of board.chunks) {
      const shown = published.get(chunk.title);
      if (shown && chunk.total > 0) expect(`${chunk.title}: ${shown}`).toBe(`${chunk.title}: ${chunk.done} / ${chunk.total}`);
    }
  });

  it('reads the Later row from the rows the board marks Plan: Later', () => {
    const later = board.rows.filter((row) => row.later).map((row) => row.id);
    const row = board.chunks.find((chunk) => chunk.wave === 'Later');
    expect(later.length).toBeGreaterThan(0);
    expect(row?.tickets).toEqual(later);
  });
});

describe('the changelog', () => {
  it('reads one entry per released version, newest first', () => {
    const releases = parseReleases(read('../../../CHANGELOG.md'));
    expect(releases.length).toBeGreaterThan(0);
    for (const release of releases) expect(release.version).toMatch(/^\d+\.\d+\.\d+$/);
    expect(releases[0].version >= releases[releases.length - 1].version).toBe(true);
  });
});
