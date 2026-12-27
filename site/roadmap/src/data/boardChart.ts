import type { Board } from './parseBacklog';

/**
 * The board's own numbers, as bars: every value is counted from the rows on the board, never typed
 * in by hand, so checking a row off moves the picture with no edit here.
 *
 * The counting rule is the one `.agent/scripts/roadmap_counts.py` uses: a row is done when its box
 * is checked or its status says Done, and a row tagged `Plan: Later` belongs to Later. That script
 * is the oracle the tests compare against.
 */

export type Bar = { label: string; done: number; total: number; percent: number };

/** What the Product view shows: the share of the plan delivered, and the rows held back for later. */
export type Delivery = { done: number; total: number; percent: number; later: number };

export type Chart = {
  delivery: Delivery;
  kinds: Bar[];
  waves: Bar[];
  /** Open bugs by severity: the one breakdown a bar cannot show on its own. */
  openBugs: { severity: string; open: number }[];
};

export const KIND_LABEL: Record<string, string> = { FT: 'Features', BG: 'Bugs', TD: 'Tech debt' };
export const SEVERITIES = ['Must', 'Should', 'Could'];

/** The wave label as the board words it, without its parenthetical: `Wave 1 (parallel)` -> `Wave 1`. */
const waveLabel = (wave: string) => wave.replace(/\s*\(.*\)$/, '').trim();
/** Later and Every wave are not waves to count: the first is counted apart, the second lists no tickets. */
const NOT_A_WAVE = new Set(['Later', 'Every wave']);

const percent = (done: number, total: number) => (total ? Math.round((done / total) * 100) : 0);
const bar = (label: string, rows: { done: boolean }[]): Bar => {
  const done = rows.filter((row) => row.done).length;
  return { label, done, total: rows.length, percent: percent(done, rows.length) };
};

/** Every row on the board, Later included: the all-rows percent. */
export function overall(board: Board): { done: number; total: number; percent: number } {
  const percent = board.total ? Math.round((board.done / board.total) * 100) : 0;
  return { done: board.done, total: board.total, percent };
}

export function boardChart(board: Board): Chart {
  // Delivery leaves the rows marked Later out of both halves: they are not promised yet.
  const planned = board.rows.filter((row) => !row.later);
  const delivered = planned.filter((row) => row.done).length;

  return {
    delivery: {
      done: delivered,
      total: planned.length,
      percent: percent(delivered, planned.length),
      later: board.rows.length - planned.length,
    },
    kinds: Object.keys(KIND_LABEL).map((kind) => bar(KIND_LABEL[kind], board.rows.filter((row) => row.kind === kind))),
    waves: waveBars(board),
    openBugs: SEVERITIES.map((severity) => ({
      severity,
      open: board.rows.filter((row) => row.kind === 'BG' && !row.done && row.severity === severity).length,
    })),
  };
}

/**
 * One bar per wave over the tickets the Roadmap table puts in it. A ticket named by two chunks of
 * the same wave counts once; a ticket named by two different waves counts in both, as the board's
 * own Roadmap table does (TD-088 is a wave 2 mockup and a wave 3 screen on purpose).
 */
function waveBars(board: Board): Bar[] {
  const order: string[] = [];
  const tickets = new Map<string, Set<string>>();
  const everyDone = new Set<string>();

  for (const chunk of board.chunks) {
    const label = waveLabel(chunk.wave);
    if (NOT_A_WAVE.has(label)) continue;
    if (!tickets.has(label)) {
      tickets.set(label, new Set());
      order.push(label);
    }
    // The `Now` chunk lists no tickets: it stands for every Done row on the board.
    if (chunk.everyDone) everyDone.add(label);
    for (const id of chunk.tickets) tickets.get(label)!.add(id);
  }

  return order.map((label) => {
    if (everyDone.has(label)) {
      const done = board.rows.filter((row) => row.done).length;
      return { label, done, total: board.rows.length, percent: percent(done, board.rows.length) };
    }
    const rows = [...(tickets.get(label) ?? [])].map((id) => ({ done: Boolean(board.byId.get(id)?.done) }));
    return bar(label, rows);
  });
}

/** Open rows of one kind, split by severity: one column of the histogram. */
export type OpenStack = { kind: string; label: string; total: number; stack: Record<string, number> };

/** Open rows in buyer words: what must land to ship, what gets polish, and what waits for later. */
export function openGroups(board: Board): { label: string; total: number }[] {
  const open = board.rows.filter((row) => !row.done);
  const count = (label: string, keep: (row: Board['rows'][number]) => boolean) => ({ label, total: open.filter(keep).length });
  return [
    count('Ship', (row) => !row.later && row.severity === 'Must'),
    count('Polish', (row) => !row.later && row.severity !== 'Must'),
    count('After launch', (row) => row.later),
  ];
}

/**
 * Everything the progress cards draw. The whole-board figure is the same `overall` the Roadmap page
 * reads, and launch scope is the same `delivery` the plain-words sentence reads: one rule each.
 */
export function progress(board: Board) {
  const { delivery } = boardChart(board);
  return {
    whole: overall(board),
    launch: { ...delivery, left: delivery.total - delivery.done },
    open: ['BG', 'TD', 'FT'].map((kind): OpenStack => {
      const rows = board.rows.filter((row) => row.kind === kind && !row.done);
      const stack = Object.fromEntries(SEVERITIES.map((sev) => [sev, rows.filter((row) => row.severity === sev).length]));
      return { kind, label: KIND_LABEL[kind], total: rows.length, stack };
    }),
  };
}

/** The donut: every row on the board exactly once, as done or as one of the open groups. */
export function donutSlices(board: Board): { label: string; total: number }[] {
  return [{ label: 'Done', total: progress(board).whole.done }, ...openGroups(board)];
}
