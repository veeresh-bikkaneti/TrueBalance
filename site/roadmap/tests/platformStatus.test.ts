import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { parseBoard } from '../src/data/parseBacklog';
import { stageRows } from '../src/data/boardStages';
import type { Pull } from '../src/data/loadSite';
import { FUTURE_NOTE, NOT_LOADED, platformStatus, plainName, windowsRing, type RingStage } from '../src/data/platformStatus';

// Built from a variable: a literal inside `new URL(..., import.meta.url)` is rewritten under jsdom.
const boardPath = '../../../docs/backlog/backlog.md';
const boardFile = new URL(boardPath, import.meta.url);
const md = readFileSync(boardFile, 'utf8');
const board = parseBoard(md);
const status = Object.fromEntries(platformStatus(board).map((s) => [s.platform, s]));
/** The repo root the counts script runs from (docs/backlog is two levels down). */
const repo = resolve(dirname(fileURLToPath(boardFile)), '../..');

/** The oracle: `.agent/scripts/roadmap_counts.py` reads the same backlog.md and prints its platform counts. */
const ORACLE = `
import importlib.util, json
spec = importlib.util.spec_from_file_location('roadmap_counts', '.agent/scripts/roadmap_counts.py')
counts = importlib.util.module_from_spec(spec)
spec.loader.exec_module(counts)
text = open('docs/backlog/backlog.md', encoding='utf-8').read()
print(json.dumps(counts.platforms(text)))
`;

function scriptCounts(): Record<string, { total: number; open: string[] }> {
  for (const python of [process.env.PYTHON, 'python3', 'python', 'py'].filter(Boolean) as string[]) {
    const run = spawnSync(python, ['-c', ORACLE], { cwd: repo, encoding: 'utf8' });
    if (run.status === 0) return JSON.parse(run.stdout);
  }
  throw new Error('no python found for the roadmap_counts oracle');
}

describe('platform status counts', () => {
  it('matches roadmap_counts.py on the same backlog.md', () => {
    const oracle = scriptCounts();
    for (const platform of ['Windows', 'Android'] as const) {
      expect(status[platform].total).toBe(oracle[platform].total);
      expect(status[platform].open.map((row) => row.id)).toEqual(oracle[platform].open);
    }
  });

  it('finds the 7 open Android launch rows from the Android gap text', () => {
    expect(status.Android.open.map((row) => row.id)).toEqual(['TD-186', 'TD-187', 'TD-188', 'TD-190', 'TD-191', 'TD-192', 'TD-193']);
    expect(status.Android.total).toBe(7);
    expect(status.Android.done).toBe(0);
  });

  it('leaves Plan: Later rows out of both platforms', () => {
    const later = board.rows.filter((row) => row.later).map((row) => row.id);
    expect(later).toContain('BG-389');
    const counted = [...status.Windows.open, ...status.Android.open].map((row) => row.id);
    for (const id of later) expect(counted).not.toContain(id);
  });

  it('lists only unfinished Windows rows as open', () => {
    const open = status.Windows.open;
    expect(open.filter((row) => row.done).map((row) => row.id)).toEqual([]);
    expect(status.Windows.done + open.length).toBe(status.Windows.total);
  });
});

describe('plainName', () => {
  it('uses the listed plain name for a launch row', () => {
    expect(plainName({ id: 'TD-181', gap: 'A W-2 cannot be taken as a paper' })).toBe('Take a W-2 as a paper');
  });

  it('has a plain name for TD-098, which can reopen', () => {
    expect(plainName({ id: 'TD-098', gap: 'Dependabot PRs are open' })).toBe('Clear the open Dependabot pull requests');
  });

  it('falls back to the first clause of the gap when no name is listed', () => {
    expect(plainName({ id: 'X-1', gap: 'Android: Something here: more detail' })).toBe('Something here');
  });
});

describe('parseBoard platform field', () => {
  it('marks Android rows and leaves others as Windows', () => {
    expect(board.byId.get('TD-186')?.platform).toBe('Android');
    expect(board.byId.get('TD-181')?.platform).toBe('Windows');
  });
});

const pull = (number: number, title: string, extra: Partial<Pull>): Pull => ({
  number, title, state: 'open', merged: false, url: '', mergedAt: null, mergeCommitSha: null,
  headRef: `feat/${number}`, body: '', labels: [], draft: false, ...extra,
});

describe('windowsRing: the Windows donut', () => {
  const open = status.Windows.open.map((row) => row.id);
  // One open Windows row in each live stage; the rest stay New.
  const [qa, peer, inProgress] = open;
  const pulls: Pull[] = [
    pull(901, `${qa} add the QA check`, { labels: ['qa'] }),
    pull(902, `${peer} ready for review`, {}),
    pull(903, `${inProgress} still drafting`, { draft: true }),
  ];
  const ring = windowsRing(board, stageRows(board.rows, pulls));
  const count = (stage: RingStage) => ring.slices.find((slice) => slice.stage === stage)?.count;

  it('has open Windows rows to fill every live stage', () => {
    expect(open.length).toBeGreaterThanOrEqual(4);
  });

  it('splits the ring by live stage from a fixture with a row in every stage', () => {
    expect(ring.live).toBe(true);
    expect(ring.message).toBeNull();
    expect(ring.slices.map((slice) => slice.stage)).toEqual(['Delivered', 'PR', 'QA', 'In progress', 'New']);
    expect(count('Delivered')).toBe(status.Windows.done);
    expect(count('PR')).toBe(1);
    expect(count('QA')).toBe(1);
    expect(count('In progress')).toBe(1);
    expect(count('New')).toBe(open.length - 3);
  });

  it('counts every Windows row once, and no Android row', () => {
    const sum = ring.slices.reduce((n, slice) => n + slice.count, 0);
    expect(ring.total).toBe(status.Windows.total);
    expect(sum).toBe(status.Windows.total);
    expect(ring.percent).toBe(status.Windows.percent);
  });

  it('falls back to done only, with the exact line, when the pull list did not load', () => {
    const fallback = windowsRing(board, stageRows(board.rows, null));
    expect(fallback.live).toBe(false);
    expect(fallback.message).toBe('Live stages not loaded, showing done only');
    expect(fallback.message).toBe(NOT_LOADED);
    expect(fallback.slices).toEqual([{ stage: 'Delivered', count: status.Windows.done }]);
  });

  it('carries the Android note under the ring', () => {
    expect(ring.note).toBe('Future releases will support Android too.');
    expect(ring.note).toBe(FUTURE_NOTE);
  });
});
