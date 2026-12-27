import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { boardChart, donutSlices, openGroups } from '../src/data/boardChart';
import { parseBoard } from '../src/data/parseBacklog';

// Built from a variable on purpose: a literal inside `new URL(..., import.meta.url)` is rewritten
// to a dev-server URL under jsdom, and then it is no longer a file to read.
const boardPath = '../../../docs/backlog/backlog.md';
const boardFile = new URL(boardPath, import.meta.url);
const board = parseBoard(readFileSync(boardFile, 'utf8'));
/** The repo root the counts script expects to be run from (docs/backlog is two levels down). */
const repo = resolve(dirname(fileURLToPath(boardFile)), '../..');

/**
 * The oracle: `.agent/scripts/roadmap_counts.py` reads the same backlog.md with the rule the board
 * uses for "done", and is the script that keeps the Roadmap table honest. Its own `rows()` and
 * `later_ids()` are imported rather than copied, so the two can never disagree about a row.
 */
const ORACLE = `
import importlib.util, json

spec = importlib.util.spec_from_file_location('roadmap_counts', '.agent/scripts/roadmap_counts.py')
counts = importlib.util.module_from_spec(spec)
spec.loader.exec_module(counts)

text = open('docs/backlog/backlog.md', encoding='utf-8').read()
done = counts.rows(text)
later = counts.later_ids(text)

severity = {}
for line in text.splitlines():
    match = counts.ROW.match(line)
    if match:
        fields = ['', *match.group('rest').split(' | ')]
        severity[match.group('id')] = fields[1].strip() if len(fields) > 1 else ''

ids = list(done)
planned = [row for row in ids if row not in later]

def bar(rows):
    return {'done': sum(1 for row in rows if done[row]), 'total': len(rows)}

# The same wave filter parseBacklog.ts applies, so both sides count the same rows of one table.
order, tickets, every_done = [], {}, set()
for line in text.splitlines():
    match = counts.LINE.match(line)
    if not match:
        continue
    wave = match.group('wave').strip()
    if wave not in {'Now', 'Later', 'Every wave', 'Owner decisions'} and not wave.startswith('Wave '):
        continue
    label = wave.partition(' (')[0].strip()
    if label in {'Later', 'Every wave'}:
        continue
    if label not in tickets:
        order.append(label)
        tickets[label] = set()
    if 'every Done row' in match.group('tickets'):
        every_done.add(label)
    tickets[label].update(counts.TICKET.findall(match.group('tickets')))

waves = {}
for label in order:
    if label in every_done:
        waves[label] = {'done': sum(1 for value in done.values() if value), 'total': len(done)}
    else:
        waves[label] = bar(tickets[label])

print(json.dumps({
    'delivery': {**bar(planned), 'later': len(later)},
    'kinds': {label: bar([row for row in ids if row.startswith(kind)])
              for kind, label in (('FT', 'Features'), ('BG', 'Bugs'), ('TD', 'Tech debt'))},
    'waves': waves,
    'openBugs': {sev: sum(1 for row in ids if row.startswith('BG') and not done[row] and severity.get(row) == sev)
                 for sev in ('Must', 'Should', 'Could')},
}))
`;

/** Run the oracle with whichever Python this machine has, in the repo root the script expects. */
function countsFromScript(): unknown {
  const tried: string[] = [];
  for (const python of [process.env.PYTHON, 'python3', 'python', 'py'].filter(Boolean) as string[]) {
    const run = spawnSync(python, ['-c', ORACLE], { cwd: repo, encoding: 'utf8' });
    if (run.status === 0) return JSON.parse(run.stdout);
    const why = `${run.stderr ?? ''}${run.error?.message ?? ''}`.trim().split('\n').pop();
    tried.push(`${python} (${why || `exit ${run.status}`})`);
  }
  throw new Error(`no Python could run roadmap_counts.py, so the counts went unchecked: ${tried.join('; ')}`);
}

const shape = (source: typeof board) => {
  const chart = boardChart(source);
  return {
    delivery: { done: chart.delivery.done, total: chart.delivery.total, later: chart.delivery.later },
    kinds: Object.fromEntries(chart.kinds.map((bar) => [bar.label, { done: bar.done, total: bar.total }])),
    waves: Object.fromEntries(chart.waves.map((bar) => [bar.label, { done: bar.done, total: bar.total }])),
    openBugs: Object.fromEntries(chart.openBugs.map((bug) => [bug.severity, bug.open])),
  };
};

describe('the board chart, counted from the live rows', () => {
  it('agrees with roadmap_counts.py on every count', () => {
    expect(shape(board)).toEqual(countsFromScript());
  });

  it('leaves the Later rows out of Delivery and counts them apart', () => {
    const { delivery } = boardChart(board);
    const later = board.rows.filter((row) => row.later).length;
    expect(delivery.later).toBe(later);
    expect(delivery.total).toBe(board.total - later);
    expect(delivery.percent).toBe(Math.round((delivery.done / delivery.total) * 100));
  });

  it('charts the three kinds, and every wave in the order the board lists them', () => {
    const chart = boardChart(board);
    expect(chart.kinds.map((bar) => bar.label)).toEqual(['Features', 'Bugs', 'Tech debt']);
    expect(chart.waves.map((bar) => bar.label)).toEqual(['Now', 'Wave 1', 'Wave 2', 'Wave 3', 'Owner decisions']);
    for (const bar of [...chart.kinds, ...chart.waves]) {
      // A stacked bar reads done out of total, and the percent is that same share rounded.
      expect(bar.total).toBeGreaterThan(0);
      expect(bar.percent).toBe(Math.round((bar.done / bar.total) * 100));
    }
  });

  it('splits the open bugs by severity, and misses none of them', () => {
    const chart = boardChart(board);
    const open = board.rows.filter((row) => row.kind === 'BG' && !row.done);
    expect(chart.openBugs.map((bug) => bug.severity)).toEqual(['Must', 'Should', 'Could']);
    expect(chart.openBugs.reduce((sum, bug) => sum + bug.open, 0)).toBe(open.length);
  });
});

describe('donut slices', () => {
  it('add up to the board done and open counts', () => {
    const [done, ...open] = donutSlices(board);
    expect([done.label, ...open.map((slice) => slice.label)]).toEqual(['Done', 'Ship', 'Polish', 'After launch']);
    expect(done.total).toBe(board.done);
    expect(open).toEqual(openGroups(board));
    expect(open.reduce((sum, slice) => sum + slice.total, 0)).toBe(board.total - board.done);
  });
});
